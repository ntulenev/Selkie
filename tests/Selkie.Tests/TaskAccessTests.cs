using System.Text.Json;
using System.Text.Json.Nodes;
using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsolatesReviewFromPrivilegedDeveloperAndResolvesSkillsBeforeStarting(bool enabled)
    {
        var project = new Project("Example", new RepositoryPath(Path.GetTempPath()))
        {
            Policy = new ExecutionPolicy
            {
                Standards = new DevelopmentStandards { Stack = "WPF", Guidelines = "Use MVVM", Skills = "audit" }
            }
        };
        var item = new WorkItem(project.Id, "Sample").WithFullAccess(true).Start().Attach("developer");
        var input = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"data":[{"skills":[{"name":"audit","path":"/audit/SKILL.md","enabled":FLAG}]}]}}
            {"id":3,"result":{"thread":{"id":"a"},"sandbox":{"type":"readOnly"},"approvalPolicy":"never"}}
            {"id":4,"result":{"turn":{"id":"b"}}}
            {"method":"item/completed","params":{"threadId":"a","item":{"type":"agentMessage","text":"ok"}}}
            {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
            """.Replace("FLAG", JsonSerializer.Serialize(enabled)));
        var output = new StringWriter();
        var attempt = new Attempt(project, item, _ => { }, (_, _) => { }, (_, _) => throw new Exception())
        {
            Profile = new AgentProfile
            {
                Name = "Review", Instructions = "Inspect carefully", Model = "m", Effort = "high", Skills = "audit"
            },
            RequireVerdict = true, StagePrompt = "Check regression"
        };
        var session = new Protocol(attempt, input, output);
        if (!enabled)
        {
            await Assert.ThrowsAsync<TurnFailedException>(() => session.RunAsync(CancellationToken.None));
            Assert.DoesNotContain("thread/start", output.ToString());
            return;
        }
        await session.RunAsync(CancellationToken.None);
        var messages = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonNode.Parse(line)!).ToArray();
        Assert.Equal("thread/start", messages[3]["method"]!.ToString());
        Assert.Equal("read-only", messages[3]["params"]!["sandbox"]!.ToString());
        var turn = messages[4]["params"]!;
        Assert.Equal("m", turn["model"]!.ToString());
        Assert.Equal("high", turn["effort"]!.ToString());
        Assert.Contains("Inspect carefully", turn["input"]![0]!["text"]!.ToString());
        Assert.Contains("Check regression", turn["input"]![0]!["text"]!.ToString());
        Assert.Contains("Technology stack: WPF", turn["input"]![0]!["text"]!.ToString());
        Assert.Contains("Use MVVM", turn["input"]![0]!["text"]!.ToString());
        Assert.Equal(2, turn["input"]!.AsArray().Count);
        Assert.Equal("/audit/SKILL.md", turn["input"]![1]!["path"]!.ToString());
        Assert.NotNull(turn["outputSchema"]!["properties"]!["passed"]);
    }

    [Theory]
    [InlineData(ProfileAccess.Workspace, true, "workspaceWrite", "on-request")]
    [InlineData(ProfileAccess.Task, false, "workspaceWrite", "on-request")]
    [InlineData(ProfileAccess.Task, true, "dangerFullAccess", "never")]
    public async Task RequiresBothTaskAndProfileForUnrestrictedAccess(ProfileAccess access, bool granted,
        string policy, string approval)
    {
        var project = new Project("Example", new RepositoryPath(Path.GetTempPath()));
        var item = new WorkItem(project.Id, "Sample").WithFullAccess(granted).Start();
        var input = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"a"},"sandbox":{"type":"POLICY"},"approvalPolicy":"APPROVAL"}}
            {"id":3,"result":{"turn":{"id":"b"}}}
            {"method":"item/completed","params":{"threadId":"a","item":{"type":"agentMessage","text":"ok"}}}
            {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
            """.Replace("POLICY", policy).Replace("APPROVAL", approval));
        var output = new StringWriter();
        var attempt = new Attempt(project, item, _ => { }, (_, _) => { }, (_, _) => throw new Exception())
        {
            Profile = new AgentProfile { Name = "Dev", Instructions = "Work", Access = access }
        };
        Assert.Equal("ok", await new Protocol(attempt, input, output).RunAsync(CancellationToken.None));
        Assert.Contains(approval == "never" ? "danger-full-access" : "workspace-write", output.ToString());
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
