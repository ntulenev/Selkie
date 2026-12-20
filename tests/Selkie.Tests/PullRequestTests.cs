using Selkie.Abstractions;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class PullRequestTests
{
    [Theory]
    [InlineData("git@github.com:org/demo.git", "org/demo")]
    [InlineData("https://github.com/org/demo", "org/demo")]
    [InlineData("https://github.com.other/org/repo", null)]
    [InlineData("https://token@github.com/org/repo", null)]
    [InlineData("ssh://git@github.com/org/demo.git", "org/demo")]
    public void HandlesGitHubOrigins(string url, string? expected) =>
        Assert.Equal(expected, PullRequests.Repository(url));

    [Fact]
    public async Task CreatesOnlyAnExplicitDraftAndReusesOpenPulls()
    {
        var review = new GitReview("dir", "feature/name", "main", "abc", "def", "") { Repository = "org/demo" };
        var calls = new List<string[]>();
        var draft = await PullRequests.QueryAsync(review, "Fix it", args =>
        {
            calls.Add(args);
            return Task.FromResult(args[1] == "list" ? "[]" : "https://github.com/org/demo/pull/42");
        });
        Assert.Equal("Draft #42", draft.PullStatus);
        Assert.Contains("--draft", calls[1]);
        Assert.Contains("feature/name", calls[1]);
        Assert.Contains("main", calls[1]);
        var existing = await PullRequests.QueryAsync(review, "Fix it", args =>
        {
            Assert.Equal("list", args[1]);
            return Task.FromResult("""
                [{"number":99,"isCrossRepository":true,"state":"OPEN"},
                 {"number":42,"isCrossRepository":false,"state":"OPEN","reviewDecision":"APPROVED",
                  "headRefOid":"other","mergeable":"MERGEABLE"}]
                """);
        });
        Assert.Contains("APPROVED", existing.PullStatus);
        Assert.Contains("Different remote revision", existing.PullStatus);
        Assert.Equal(draft.PullUrl, existing.PullUrl);
        var absent = await PullRequests.QueryAsync(review, null, _ => Task.FromResult("[]"));
        Assert.Null(absent.PullUrl);
    }
}
