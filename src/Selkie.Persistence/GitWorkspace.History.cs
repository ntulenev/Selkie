using System.Globalization;
using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Reads NUL-delimited commit metadata and lazily loads first-parent patches.
/// </summary>
public sealed partial class GitWorkspace
{
    /// <inheritdoc/>
    public async Task<GitTimeline> TimelineAsync(RepositoryPath path, bool current, int skip, int limit,
        CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var root = await ReadGit(path, token, "rev-parse", "--show-toplevel");
        if (new RepositoryPath(root.TrimEnd()) != path)
            throw new InvalidOperationException("The selected directory is no longer a repository root.");
        var status = await ReadGit(path, token, "status", "--porcelain=v1", "--no-renames", "--branch", "-z");
        var entries = status.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var head = await ReadGit(path, token, "rev-parse", "--revs-only", "HEAD");
        var log = current && string.IsNullOrWhiteSpace(head) ? "" :
            await ReadGit(path, token, "log", "--topo-order", "--no-color", "--no-show-signature",
                "--encoding=UTF-8", "--decorate=short", "-z", "--format=%H%x00%P%x00%an%x00%aI%x00%D%x00%s",
                $"--skip={skip}", $"--max-count={checked(limit + 1)}", current ? "HEAD" : "--all", "--");
        var rows = new List<GitCommit>();
        if (log.Length > 0)
        {
            var fields = log.Split('\0');
            var cursor = 0;
            while (cursor < fields.Length - 1)
            {
                rows.Add(new GitCommit
                {
                    Id = fields[cursor++],
                    Parents = fields[cursor++].Split(' ', StringSplitOptions.RemoveEmptyEntries),
                    Author = fields[cursor++],
                    Authored = DateTimeOffset.Parse(fields[cursor++], CultureInfo.InvariantCulture),
                    References = fields[cursor++],
                    Subject = fields[cursor++]
                });
            }
        }
        return new GitTimeline
        {
            Checkout = entries.FirstOrDefault()?.TrimStart('#', ' ') ?? "",
            Pending = entries.Skip(1).ToArray(), More = rows.Count > limit, Commits = rows.Take(limit).ToArray()
        };
    }

    /// <inheritdoc/>
    public async Task<GitChange[]> FilesAsync(RepositoryPath path, GitCommit commit, CancellationToken token)
    {
        var raw = await ReadGit(path, token, [.. Comparison(commit), "--name-status", "-z", "--"]);
        var entries = raw.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var files = new List<GitChange>();
        var cursor = 0;
        while (cursor < entries.Length)
        {
            var status = entries[cursor++];
            var previous = status.StartsWith('R') || status.StartsWith('C') ? entries[cursor++] : null;
            files.Add(new GitChange { Status = status, Previous = previous, Path = entries[cursor++] });
        }
        return files.ToArray();
    }

    /// <inheritdoc/>
    public Task<string> PatchAsync(RepositoryPath path, GitCommit commit, GitChange file, CancellationToken token)
    {
        string[] paths = file.Previous == null ? [file.Path] : [file.Previous, file.Path];
        return ReadGit(path, token, [.. Comparison(commit), "--patch", "--", .. paths]);
    }

    private static string[] Comparison(GitCommit commit)
    {
        string[] ids = commit.Parents.Length == 0 ? [commit.Id] : [commit.Parents.First(), commit.Id];
        if (ids.Any(id => id.Length is not (SHA1_LENGTH or SHA256_LENGTH) || !id.All(Uri.IsHexDigit)))
            throw new ArgumentException("Select a full commit ID from the history.");
        return ["diff-tree", "--root", "--no-commit-id", "-r", "--find-renames",
            "--no-ext-diff", "--no-textconv", "--no-color", .. ids];
    }

    private static async Task<string> ReadGit(RepositoryPath path, CancellationToken token, params string[] args)
    {
        var result = await Run("git", path.Value, token,
            ["--no-pager", "--no-optional-locks", "--literal-pathspecs", "-c", "core.fsmonitor=false", .. args],
            cleanGitEnvironment: true);
        if (result.ExitCode != 0) throw new IOException(result.Error.Trim());
        return result.Output;
    }

    private const int SHA1_LENGTH = 40;
    private const int SHA256_LENGTH = 64;
}
