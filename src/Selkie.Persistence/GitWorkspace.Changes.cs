using System.Text.RegularExpressions;
using Selkie.Abstractions;

namespace Selkie.Persistence;

/// <summary>
/// Reads pending and already committed patches separately so the selection matches the next commit.
/// </summary>
public sealed partial class GitWorkspace
{
    private static async Task<IReadOnlyList<GitFile>> ReadChanges(string path, string? baseline,
        CancellationToken token)
    {
        var result = new List<GitFile>();
        var staged = new Dictionary<string, int>(StringComparer.Ordinal);
        var size = 0;
        var flags = new[] { "--no-color", "--no-ext-diff", "--no-textconv", "--no-renames", "--no-relative" };
        var indexPatch = Patch(["--cached", "HEAD"]);
        var pendingPatch = Patch([]);
        var committedPatch = baseline == null ? Task.FromResult("") : Patch([baseline, "HEAD"]);
        var otherPaths = Git(path, token, "ls-files", "-z", "--others", "--exclude-standard");
        await Task.WhenAll(indexPatch, pendingPatch, committedPatch, otherPaths);
        Tracked(await indexPatch, true);
        for (var index = 0; index < result.Count; index++) staged.Add(result[index].Path, index);
        Tracked(await pendingPatch, true);
        var files = await otherPaths;
        var untracked = files.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (untracked.Count(file => !staged.ContainsKey(file)) + result.Count > MAX_FILES)
            throw new InvalidDataException(LARGE_DIFF);
        if (untracked.Any(file => file.EndsWith('/')))
            throw new InvalidOperationException("Review nested repositories in Git first.");
        if (untracked.Length == 1)
        {
            var file = untracked[0];
            var patch = await Git(path, token, ["diff", "--no-index", "--binary", .. flags, "--", "/dev/null", file]);
            Add(file, "A", patch, true);
        }
        else if (untracked.Length > 1)
        {
            var raw = await UntrackedDiffAsync(path, untracked, flags, token);
            Tracked(raw, true, untracked);
        }
        Tracked(await committedPatch, false);
        return result;

        Task<string> Patch(string[] revisions) => Git(path, token,
            ["--no-optional-locks", "diff", "--raw", "-z", "--patch", "--binary", .. flags, .. revisions, "--"]);

        void Tracked(string raw, bool pending, string[]? expected = null)
        {
            if (raw.Length == 0 && expected == null) return;
            const string separator = "\0\0";
            var end = raw.IndexOf(separator, StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException("Unable to read Git file headers.");
            var parts = raw[..end].Split('\0');
            var text = raw[(end + separator.Length)..];
            var patches = Regex.Split(text, "(?m)(?=^diff --git )").Where(p => p.Length != 0).ToArray();
            if (parts.Length != patches.Length * FIELDS)
                throw new InvalidDataException("Files changed or have unresolved conflicts. Refresh the review.");
            if (expected != null && (expected.Length != patches.Length ||
                !expected.ToHashSet(StringComparer.Ordinal).SetEquals(parts.Where((_, index) => index % FIELDS == 1))))
                throw new InvalidDataException("Untracked files changed. Refresh the review.");
            for (var index = 0; index < patches.Length; index++)
                Add(parts[index * FIELDS + 1], parts[index * FIELDS].Split(' ').Last(), patches[index], pending);
        }

        void Add(string name, string status, string patch, bool pending)
        {
            if (pending && staged.TryGetValue(name, out var index))
            {
                var cached = result[index];
                var combined = $"Staged changes\n{cached.Patch}\nWorking tree changes\n{patch}";
                size += combined.Length - cached.Patch.Length;
                if (size > MAX_PATCH_SIZE) throw new InvalidDataException(LARGE_DIFF);
                result[index] = cached with
                {
                    Patch = combined, Status = cached.Status + status, PartiallyStaged = true
                };
                return;
            }
            size += patch.Length;
            if (size > MAX_PATCH_SIZE || result.Count >= MAX_FILES) throw new InvalidDataException(LARGE_DIFF);
            result.Add(new GitFile(name, status, patch, pending));
        }
    }

    private static async Task<string> UntrackedDiffAsync(string path, string[] files, string[] flags,
        CancellationToken token)
    {
        // Intent-to-add lets Git render the entire set in one diff. Both its index and empty blob
        // live outside the checkout, and the environment is scoped to these two processes.
        var preview = Directory.CreateTempSubdirectory("selkie-diff-");
        try
        {
            preview.CreateSubdirectory("objects");
            var list = Path.Combine(preview.FullName, "paths");
            await File.WriteAllTextAsync(list, string.Join('\0', files) + '\0', token);
            await PreviewAsync("--literal-pathspecs", "add", "--intent-to-add", $"--pathspec-from-file={list}",
                "--pathspec-file-nul");
            return await PreviewAsync(["diff", "--ita-invisible-in-index", "--raw", "-z", "--patch",
                "--binary", .. flags, "--"]);
        }
        finally
        {
            foreach (var file in preview.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            preview.Delete(true);
        }

        async Task<string> PreviewAsync(params string[] args)
        {
            var result = await Run("git", path, token,
                ["--no-optional-locks", "-c", "core.splitIndex=false", "-c", $"core.hooksPath={preview.FullName}", .. args],
                cleanGitEnvironment: true, preview: preview);
            if (result.ExitCode != 0) throw new IOException($"Git could not preview new files. {result.Error}");
            return result.Output;
        }
    }

    private const string LARGE_DIFF = "Review this large diff in Git.";
    private const int FIELDS = 2;
}
