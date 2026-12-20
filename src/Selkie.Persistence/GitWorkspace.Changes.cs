using System.Text.RegularExpressions;
using Selkie.Abstractions;

namespace Selkie.Persistence;

/// <summary>
/// Reads pending and already committed patches separately so the selection matches the next commit.
/// </summary>
public sealed partial class GitWorkspace
{
    private static async Task<IReadOnlyList<GitFile>> ReadChanges(string path, string? baseline, CancellationToken token)
    {
        var result = new List<GitFile>();
        var size = 0;
        var flags = new[] { "--no-color", "--no-ext-diff", "--no-textconv", "--no-renames", "--no-relative" };
        await Tracked(["HEAD"], true);
        var files = await Git(path, token, "ls-files", "-z", "--others", "--exclude-standard");
        var untracked = files.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (untracked.Length + result.Count > MAX_FILES) throw new InvalidDataException(LARGE_DIFF);
        foreach (var file in untracked)
        {
            if (file.EndsWith('/')) throw new InvalidOperationException("Review nested repositories in Git first.");
            var patch = await Git(path, token, ["diff", "--no-index", "--binary", .. flags, "--", "/dev/null", file]);
            Add(file, "A", patch, true);
        }
        if (baseline != null) await Tracked([baseline, "HEAD"], false);
        return result;

        async Task Tracked(string[] revisions, bool pending)
        {
            var names = await Git(path, token, ["diff", "--name-status", "-z", .. flags, .. revisions, "--"]);
            if (names.Length == 0) return;
            var parts = names.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            var text = await Git(path, token, ["diff", "--binary", .. flags, .. revisions, "--"]);
            if (text.Length > MAX_PATCH_SIZE) throw new InvalidDataException(LARGE_DIFF);
            var patches = Regex.Split(text, "(?m)(?=^diff --git )").Where(p => p.Length != 0).ToArray();
            if (parts.Length != patches.Length * FIELDS)
                throw new InvalidDataException("Files changed or have unresolved conflicts. Refresh the review.");
            for (var index = 0; index < patches.Length; index++)
                Add(parts[index * FIELDS + 1], parts[index * FIELDS], patches[index], pending);
        }

        void Add(string name, string status, string patch, bool pending)
        {
            size += patch.Length;
            if (size > MAX_PATCH_SIZE || result.Count >= MAX_FILES) throw new InvalidDataException(LARGE_DIFF);
            result.Add(new GitFile(name, status, patch, pending));
        }
    }

    private const string LARGE_DIFF = "Review this large diff in Git.";
    private const int FIELDS = 2;
}
