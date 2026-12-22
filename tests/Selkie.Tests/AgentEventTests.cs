using System.Text.Json;
using System.Text.Json.Nodes;
using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Xunit;

namespace Selkie.Tests;

public sealed class AgentEventTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"questions":[]}""")]
    [InlineData("""{"questions":[null]}""")]
    [InlineData("""{"questions":[{}]}""")]
    [InlineData("""{"questions":[{"id":"a","question":" "}]}""")]
    [InlineData("""{"questions":[{"question":"How?"}]}""")]
    [InlineData("""{"questions":[{"id":"","question":"How?"}]}""")]
    public async Task MalformedQuestionStopsBeforePrompting(string request)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ServerRequests.RespondAsync(Create(), "item/tool/requestUserInput", JsonNode.Parse(request)!));
    }

    [Fact]
    public async Task UnsupportedInteractionsReturnExplicitErrors()
    {
        var attempt = Create();
        var secret = JsonNode.Parse("""{"questions":[{"id":"a","question":"How?","isSecret":true}]}""")!;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServerRequests.RespondAsync(attempt, "item/tool/requestUserInput", secret));
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            ServerRequests.RespondAsync(attempt, "other", new JsonObject()));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ServerRequests.RespondAsync(attempt, "item/permissions/requestApproval", new JsonObject()));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServerRequests.RespondAsync(Attempt.Analysis(attempt.Project, "review"),
                "item/permissions/requestApproval", new JsonObject()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DecisionsAreScopedToOneTurn(bool grant)
    {
        var attempt = Create() with { Ask = (_, _) => Task.FromResult(HumanReply.Decide(grant)) };
        var requested = JsonNode.Parse("""{"permissions":{"network":{"enabled":true}}}""")!;
        var reply = await ServerRequests.RespondAsync(attempt, "item/permissions/requestApproval", requested);
        var payload = JsonSerializer.SerializeToNode(reply)!;
        Assert.Equal("turn", payload["scope"]!.ToString());
        Assert.Equal(grant, payload["permissions"]!["network"] != null);
        var file = await ServerRequests.RespondAsync(attempt, "item/fileChange/requestApproval", new JsonObject());
        Assert.Equal(grant ? "accept" : "decline", JsonSerializer.SerializeToNode(file)!["decision"]!.ToString());
    }

    [Fact]
    public void PartialCountersAreNotReportedAsActualUsage()
    {
        var fields = new[] { "inputTokens", "outputTokens", "cachedInputTokens", "reasoningOutputTokens", "totalTokens" };
        foreach (var key in fields)
        {
            var data = new JsonObject();
            foreach (var field in fields) data[field] = 2L;
            Assert.NotNull(Telemetry.Tokens(data));
            data.Remove(key);
            Assert.Null(Telemetry.Tokens(data));
            data[key] = -1L;
            Assert.Null(Telemetry.Tokens(data));
            data[key] = "unknown";
            Assert.Null(Telemetry.Tokens(data));
        }
        Assert.Null(Telemetry.Tokens(null));
        Assert.Empty(Telemetry.Limits(null));
        var windows = Telemetry.Limits(JsonNode.Parse("""
            {"primary":{"usedPercent":2147483648},
             "secondary":{"usedPercent":100,"windowDurationMins":2147483648,"resetsAt":253402300800}}
            """));
        var actual = Assert.Single(windows);
        Assert.Null(actual.Minutes);
        Assert.Null(actual.Resets);
        Assert.Equal(100, actual.UsedPercent);
    }

    private static Attempt Create()
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()));
        return new Attempt(project, new WorkItem(project.Id, "Sample").Start(), _ => { }, (_, _) => { },
            (_, _) => throw new InvalidOperationException("Unexpected question"));
    }
}
