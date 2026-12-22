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
        if (untracked.Count(file => !staged.ContainsKey(file)) + result.Count > MAX_FILES) throw new InvalidDataException(LARGE_DIFF);
        foreach (var file in untracked)
        {
            if (file.EndsWith('/')) throw new InvalidOperationException("Review nested repositories in Git first.");
            var patch = await Git(path, token, ["diff", "--no-index", "--binary", .. flags, "--", "/dev/null", file]);
            Add(file, "A", patch, true);
        }
        Tracked(await committedPatch, false);
        return result;

        Task<string> Patch(string[] revisions) => Git(path, token,
            ["--no-optional-locks", "diff", "--raw", "-z", "--patch", "--binary", .. flags, .. revisions, "--"]);

        void Tracked(string raw, bool pending)
        {
            if (raw.Length == 0) return;
            const string separator = "\0\0";
            var end = raw.IndexOf(separator, StringComparison.Ordinal);
            if (end < 0) throw new InvalidDataException("Unable to read Git file headers.");
            var parts = raw[..end].Split('\0');
            var text = raw[(end + separator.Length)..];
            var patches = Regex.Split(text, "(?m)(?=^diff --git )").Where(p => p.Length != 0).ToArray();
            if (parts.Length != patches.Length * FIELDS)
                throw new InvalidDataException("Files changed or have unresolved conflicts. Refresh the review.");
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

    private const string LARGE_DIFF = "Review this large diff in Git.";
    private const int FIELDS = 2;
}
