using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Selkie.Abstractions;

namespace Selkie.Persistence;

/// <summary>
/// Maps a GitHub origin and the reviewed branch pair to explicit GitHub CLI operations.
/// </summary>
public sealed class PullRequests : IPullRequestProvider
{
    string? IPullRequestProvider.Identify(string remote) => Repository(remote);

    Task<GitReview> IPullRequestProvider.QueryAsync(GitReview review, string? title, Func<string[], Task<string>> run)
        => QueryAsync(review, title, run);

    internal static string? Repository(string remote)
    {
        var match = _origin.Match(remote.Trim());
        if (!match.Success) return null;
        var repo = match.Groups["repo"].Value;
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo[..^SUFFIX_LENGTH];
        return repo.Split('/').Any(s => s is "" or "." or "..") ? null : repo;
    }

    internal static async Task<GitReview> QueryAsync(GitReview review, string? title, Func<string[], Task<string>> gh)
    {
        var repo = review.Repository ?? throw new InvalidOperationException("Set origin to a GitHub repository.");
        if (review.Target.Length == 0) throw new InvalidOperationException("Select a project branch first.");
        var response = await gh(["pr", "list", "--repo", $"github.com/{repo}", "--state", "all",
            "--head", review.Branch, "--base", review.Target, "--json",
            "number,state,isDraft,isCrossRepository,mergeable,reviewDecision,headRefOid"]);
        var pulls = JsonNode.Parse(response)!.AsArray().OfType<JsonObject>()
            .Where(pr => pr["isCrossRepository"]?.GetValue<bool>() == false)
            .OrderByDescending(pr => pr["state"]?.ToString() == "OPEN")
            .ThenByDescending(pr => pr["number"]!.GetValue<int>());
        var current = pulls.FirstOrDefault();
        if (title != null && current?["state"]?.ToString() != "OPEN")
        {
            var url = (await gh(["pr", "create", "--draft", "--repo", $"github.com/{repo}",
                "--base", review.Target, "--head", review.Branch, "--title", title,
                "--body", "Changes prepared for review in Selkie."])).Trim();
            if (!url.StartsWith($"https://github.com/{repo}/pull/", StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(url.Split('/').Last(), out var number))
                throw new IOException("Check PR status before trying again.");
            return review with
            {
                PullUrl = $"https://github.com/{repo}/pull/{number}", PullStatus = $"Draft #{number}"
            };
        }
        if (current == null) return review with { PullStatus = "No pull request for this branch pair" };
        var id = current["number"]!.GetValue<int>();
        var status = current["state"]?.ToString();
        if (status == "OPEN" && current["isDraft"]?.GetValue<bool>() == true) status = "Draft";
        var details = new[] { $"#{id}", status, current["reviewDecision"]?.ToString(),
            current["mergeable"]?.ToString(), current["headRefOid"]?.ToString() == review.Commit
                ? null : "Different remote revision" };
        return review with
        {
            PullStatus = string.Join("   ·   ", details.Where(s => !string.IsNullOrEmpty(s))),
            PullUrl = $"https://github.com/{repo}/pull/{id}"
        };
    }

    private const int SUFFIX_LENGTH = 4;
    private static readonly Regex _origin = new(
        @"^(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)(?<repo>[\w-]+/[A-Za-z0-9._-]+)/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
