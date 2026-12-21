using System.Globalization;
using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Applies literal commit searches before selecting a page of graph metadata.
/// </summary>
public sealed partial class GitWorkspace
{
    private static async Task<string> ReadLogAsync(RepositoryPath path, string scope, int skip, int count,
        CommitSearch? search, CancellationToken token)
    {
        string[] options = ["log", "--no-color", "--no-show-signature", "--encoding=UTF-8", "--decorate=short",
            "-z", "--format=%H%x00%P%x00%an%x00%aI%x00%D%x00%s"];
        var text = search?.Text.Trim() ?? "";
        if (search != null && (text.Length == 0 || text.IndexOfAny(['\n', '\r', '\0']) >= 0))
            throw new ArgumentException("Enter a single search term.");
        if (search?.Field == CommitField.Hash)
        {
            if (text.Length < MIN_PREFIX || text.Length > SHA256_LENGTH || !text.All(Uri.IsHexDigit))
                throw new ArgumentException("Enter at least four hexadecimal characters of the commit ID.");
            // Walk only IDs so a prefix can never resolve to an unreachable object or an arbitrary revision.
            var matches = new List<string>();
            await ReadFieldsAsync(path, ["rev-list", "--topo-order", scope, "--"], line =>
            {
                if (line.StartsWith(text, StringComparison.OrdinalIgnoreCase) && skip-- <= 0)
                    matches.Add(line.TrimEnd('\r'));
                return matches.Count < count;
            }, token, '\n');
            if (matches.Count == 0) return "";
            return await ReadGit(path, token, [.. options, "--no-walk=unsorted", .. matches, "--"]);
        }

        string[] filter = search?.Field switch
        {
            null => [],
            CommitField.Author => ["--fixed-strings", "--regexp-ignore-case", $"--author={text}"],
            CommitField.Message => ["--fixed-strings", "--regexp-ignore-case", $"--grep={text}"],
            CommitField.Date => DateFilter(text),
            _ => throw new ArgumentOutOfRangeException(nameof(search))
        };
        return await ReadGit(path, token, [.. options, "--topo-order", .. filter,
            $"--skip={skip}", $"--max-count={count}", scope, "--"]);
    }

    private static string[] DateFilter(string text)
    {
        const string format = "yyyy-MM-dd";
        if (!DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new ArgumentException("Enter a UTC commit date as YYYY-MM-DD.");
        return [$"--since-as-filter={text}T00:00:00Z", $"--until={text}T23:59:59Z"];
    }

    private const int MIN_PREFIX = 4;
}
