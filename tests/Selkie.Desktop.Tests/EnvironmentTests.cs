using Selkie.App.Hosting;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class EnvironmentTests
{
    [Fact]
    public void FailedResponsesCannotPassEvenWhenTheyContainTheExpectedText()
    {
        var spec = new SavedRequest { Expect = "GBP" };
        Assert.False(AcceptanceVerifier.Matches(spec, "HTTP 500\nGBP"));
        Assert.True(AcceptanceVerifier.Matches(spec, "HTTP 200\nGBP"));
        Assert.False(AcceptanceVerifier.Matches(spec with { Method = "MCP call" },
            "{\"isError\":true,\"message\":\"GBP\"}"));
    }

    [Fact]
    public void StartsRequirementsOnceAndRejectsBrokenGroups()
    {
        var api = new LaunchProfile { Name = "api", After = "storage", Grouped = true };
        var storage = new LaunchProfile { Name = "storage", Grouped = true };
        Assert.Equal([storage, api], ServiceGroup.Order([api, storage, new LaunchProfile()]));
        Assert.Throws<ArgumentException>(() => ServiceGroup.Order([api]));
        Assert.Throws<ArgumentException>(() => ServiceGroup.Order([api, storage with { After = "api" }]));
    }
}
