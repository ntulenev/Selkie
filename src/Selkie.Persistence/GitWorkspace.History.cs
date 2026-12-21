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
        CancellationToken token, CommitSearch? search = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var root = await ReadGit(path, token, "rev-parse", "--show-toplevel");
        if (new RepositoryPath(root.TrimEnd()) != path)
            throw new InvalidOperationException("The selected directory is no longer a repository root.");
        var unborn = current && string.IsNullOrWhiteSpace(await ReadGit(path, token, "rev-parse", "--revs-only", "HEAD"));
        var log = unborn ? "" : await ReadLogAsync(path, current ? "HEAD" : "--all", skip, checked(limit + 1),
            search, token);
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
            More = rows.Count > limit, Commits = rows.Take(limit).ToArray()
        };
    }

    /// <inheritdoc/>
    public async Task<GitChangePage> FilesAsync(RepositoryPath path, GitCommit commit, CancellationToken token,
        int offset = 0, string filter = "", string? directory = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        var files = new List<GitChange>();
        var directories = new Dictionary<string, int>(StringComparer.Ordinal);
        var total = 0;
        string? status = null;
        string? previous = null;
        await ReadFieldsAsync(path, [.. Comparison(commit), "--name-status", "-z", "--"], field =>
        {
            if (status == null) status = field;
            else if (previous == null && (status.StartsWith('R') || status.StartsWith('C'))) previous = field;
            else
            {
                var separator = field.LastIndexOf('/');
                var parent = separator < 0 ? "" : field[..separator];
                directories[parent] = directories.GetValueOrDefault(parent) + 1;
                if ((directory == null || parent == directory) &&
                    (field.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                     previous?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true))
                {
                    if (total >= offset && files.Count < GitChangePage.SIZE)
                        files.Add(new GitChange { Status = status, Previous = previous, Path = field });
                    total++;
                }
                status = null;
                previous = null;
            }
            return true;
        }, token);
        if (status != null) throw new InvalidDataException("Incomplete Git change record.");
        return new GitChangePage { Files = [.. files], Total = total, Directories = directories };
    }

    /// <inheritdoc/>
    public async Task<GitPatch> PatchAsync(RepositoryPath path, GitCommit commit, GitChange file,
        CancellationToken token)
    {
        string[] paths = file.Previous == null ? [file.Path] : [file.Previous, file.Path];
        var text = new System.Text.StringBuilder();
        var lines = 0;
        var width = 0;
        var truncated = false;
        await StreamGitAsync(path, [.. Comparison(commit), "--patch", "--", .. paths], block =>
        {
            foreach (var character in block.Span)
            {
                if (text.Length >= PREVIEW_CHARACTERS || lines >= PREVIEW_LINES ||
                    (width >= PREVIEW_COLUMNS && character != '\n'))
                {
                    if (text.Length > 0 && char.IsHighSurrogate(text[^1])) text.Length--;
                    truncated = true;
                    return false;
                }
                text.Append(character);
                if (character == '\n')
                {
                    lines++;
                    width = 0;
                }
                else width++;
            }
            return true;
        }, token);
        return new GitPatch { Text = text.ToString(), Truncated = truncated };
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
        var result = await Run("git", path.Value, token, HistoryArguments(args), cleanGitEnvironment: true);
        if (result.ExitCode != 0) throw new IOException(result.Error.Trim());
        return result.Output;
    }

    private const int SHA1_LENGTH = 40;
    private const int PREVIEW_CHARACTERS = 128 * 1024;
    private const int PREVIEW_LINES = 2000;
    private const int PREVIEW_COLUMNS = 4096;
    private const int SHA256_LENGTH = 64;
}
