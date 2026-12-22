using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class PublicationTests
{
    [Theory]
    [InlineData("1.2.3")]
    [InlineData("v1.2")]
    [InlineData("v1.2.3.4")]
    [InlineData("v01.2.3")]
    [InlineData("v1.2.3-preview")]
    public async Task InvalidTagsNeverReachGit(string tag)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Publish(RepositoryOperation.InspectTag, tag));
        Assert.Empty(_commands);
    }

    [Fact]
    public async Task BranchCreationAndInspectionRequireAnExactTag()
    {
        Assert.Contains("Clean", await Publish(RepositoryOperation.VerifyRelease));
        Assert.Empty(_commands);
        Assert.Contains("release/v1.2.3", await Publish(RepositoryOperation.ReleaseBranch));
        Assert.Equal("git branch release/v1.2.3 abc", Assert.Single(_commands));
        Assert.Equal(Identity, await Publish(RepositoryOperation.InspectTag));
        _commit = "outdated";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publish(RepositoryOperation.PushRelease));
        _commit = "abc";
        _fetch = "https://github.com/elsewhere/sample.git";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publish(RepositoryOperation.PushRelease));
        _fetch = _push + "\n" + _push;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publish(RepositoryOperation.InspectTag));
        _fetch = _push = "local";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publish(RepositoryOperation.InspectTag));
        Assert.DoesNotContain(_commands, command => command.Contains("--atomic"));
    }

    [Fact]
    public async Task PushRequiresTheReviewedDestinationAndPropagatesGitErrors()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publish(RepositoryOperation.PushRelease, destination: "old"));
        Assert.DoesNotContain(_commands, command => command.Contains("--atomic"));
        _fail = true;
        await Assert.ThrowsAsync<IOException>(() => Publish(RepositoryOperation.PushRelease));
        _fail = false;
        Assert.Contains("Pushed main", await Publish(RepositoryOperation.PushRelease));
        Assert.Equal("git -c push.followTags=false push --atomic --no-recurse-submodules origin " +
            "abc:refs/heads/main annotated:refs/tags/v1.2.3", _commands.Last());
    }

    [Fact]
    public async Task DraftRequiresRemoteAnnotatedTagAndOnlyCreatesADraft()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Publish(RepositoryOperation.DraftRelease));
        Assert.DoesNotContain(_commands, command => command.StartsWith("gh "));
        _remote = "annotated\trefs/tags/v1.2.3";
        _fail = true;
        await Assert.ThrowsAsync<IOException>(() => Publish(RepositoryOperation.DraftRelease));
        _fail = false;
        Assert.Contains("Review", await Publish(RepositoryOperation.DraftRelease));
        Assert.Equal("gh release create v1.2.3 --repo github.com/team/sample --verify-tag --draft " +
            "--generate-notes --title v1.2.3", _commands.Last());
    }

    private Task<string> Publish(RepositoryOperation operation, string tag = "v1.2.3", string destination = Identity)
    {
        var request = new RepositoryRequest
        {
            Head = "abc", Branch = "main", Operation = operation, Tag = tag, Destination = destination
        };
        return new GitWorkspace(new PullRequests(), Execute).Publication(
            new Project("Local", new RepositoryPath(Path.GetTempPath())), request, default);
    }

    private Task<(int, string, string)> Execute(string tool, string path, CancellationToken token, string[] arguments)
    {
        _commands.Add(tool + " " + string.Join(" ", arguments));
        var result = arguments[0] switch
        {
            "rev-parse" => arguments.Last().EndsWith("^{tag}") ? "annotated" : _commit,
            "remote" => arguments.Contains("--push") ? _push : _fetch,
            "ls-remote" => _remote,
            "branch" or "-c" or "release" => "",
            _ => throw new InvalidOperationException()
        };
        return Task.FromResult((_fail && (tool == "gh" || arguments.Contains("push")) ? 1 : 0, result, "failed"));
    }

    private const string Identity = "github.com/team/sample · annotated";
    private readonly List<string> _commands = [];
    private string _commit = "abc";
    private string _fetch = "https://github.com/team/sample.git";
    private string _push = "https://github.com/team/sample.git";
    private string _remote = "";
    private bool _fail;
}
