using System.Text.Json;
using System.Text.Json.Nodes;
using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Xunit;

namespace Selkie.Tests;

public sealed class TaskAccessTests
{
    [Fact]
    public void RevokingAccessDiscardsTheOldSessionButKeepsHistoryAndIdentity()
    {
        var queued = new WorkItem(ProjectId.New(), "Run");
        Assert.False(queued.FullAccess);
        var active = queued.WithFullAccess(true).Start().Attach("privileged");
        Assert.Throws<InvalidOperationException>(() => active.WithFullAccess(false));
        var stopped = active.Fail(Block.Interrupted, "Stopped");
        Assert.True(stopped.Start().FullAccess);
        Assert.Equal("privileged", stopped.Start().ThreadId);
        var reset = stopped.WithFullAccess(false).Start();
        Assert.Null(reset.ThreadId);
        Assert.False(reset.FullAccess);
        Assert.Equal(queued.Id, reset.Id);
        Assert.Equal(2, reset.Attempt);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SendsExplicitPolicyOnlyForOptedInTasks(bool enabled, bool resume)
    {
        var output = new StringWriter();
        var protocol = Session(enabled, resume, true, output);
        await protocol.RunAsync(CancellationToken.None);
        var messages = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonNode.Parse(line)!).ToArray();
        Assert.Equal(resume ? "thread/resume" : "thread/start", messages[2]["method"]!.ToString());
        var settings = messages[2]["params"]!;
        Assert.Equal(enabled ? "danger-full-access" : null, settings["sandbox"]?.ToString());
        Assert.Equal(enabled ? "never" : null, settings["approvalPolicy"]?.ToString());
        Assert.Equal("user", settings["approvalsReviewer"]!.ToString());
        Assert.Equal("turn/start", messages[3]["method"]!.ToString());
    }

    [Fact]
    public async Task DoesNotStartATurnWhenTheServerCannotGrantRequestedAccess()
    {
        var output = new StringWriter();
        var session = Session(true, false, false, output);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunAsync(CancellationToken.None));
        Assert.DoesNotContain("turn/start", output.ToString());
    }

    private static Protocol Session(bool enabled, bool resume, bool granted, StringWriter output)
    {
        var project = new Project("Example", new RepositoryPath(Path.GetTempPath()));
        var item = new WorkItem(project.Id, "Sample").WithFullAccess(enabled).Start();
        if (resume) item = item.Attach("a").Fail(Block.Interrupted, "Stopped").Start();
        var started = new
        {
            id = 2,
            result = new
            {
                thread = new { id = "a" }, sandbox = new { type = granted ? "dangerFullAccess" : "readOnly" },
                approvalPolicy = granted ? "never" : "on-request"
            }
        };
        var input = new StringReader("""
            {"id":1,"result":{}}
            THREAD
            {"id":3,"result":{"turn":{"id":"b"}}}
            {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
            """.Replace("THREAD", JsonSerializer.Serialize(started)));
        var attempt = new Attempt(project, item, _ => { }, (_, _) => { },
            (_, _) => throw new InvalidOperationException("Unexpected request"));
        return new Protocol(attempt, input, output);
    }
}
