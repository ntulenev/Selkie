using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Workflows;
using Selkie.Models.Projects;
using System.Text.Json.Nodes;
using Xunit;

namespace Selkie.Tests;

public sealed class ProtocolTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"data":[]}""")]
    [InlineData("""{"data":[null,{},{"name":"rates","tools":{"fetch":{},"list":{}}}]}""")]
    public async Task ReportsAvailableMcpToolsAndKeepsOnlyTheCurrentTurn(string inventory)
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()))
        {
            Policy = new ExecutionPolicy { ListMcp = true }
        };
        var events = new List<(string Source, string Text)>();
        var attempt = new Attempt(project, new WorkItem(project.Id, "Sample").Start(), _ => { },
            (source, text) => events.Add((source, text)), (_, _) => throw new InvalidOperationException());
        using var reader = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":INVENTORY}
            {"id":3,"result":{"thread":{"id":"t"}}}
            {"id":4,"result":{"turn":{"id":"u"}}}
            {"method":"account/rateLimits/updated"}
            {"method":"turn/completed","params":{"threadId":"t","turn":{"id":"other"}}}
            {"method":"turn/completed","params":{"threadId":"t"}}
            {"method":"item/started","params":{"item":{"type":"commandExecution","id":"cmd","command":"dotnet build"}}}
            {"method":"item/commandExecution/outputDelta","params":{"itemId":"cmd","delta":"building"}}
            {"method":"item/completed","params":{"item":{"type":"commandExecution","id":"cmd","exitCode":0}}}
            {"method":"item/completed","params":{"item":{"type":"fileChange"}}}
            {"method":"item/completed","params":{"item":{"type":"fileChange","changes":[{"kind":{"type":"add"},"path":"a"}]}}}
            {"method":"error","params":{"error":{"message":"retry"}}}
            {"method":"error","params":{"detail":"other"}}
            {"method":"thread/tokenUsage/updated","params":{}}
            {"method":"item/completed","params":{"item":{"type":"agentMessage","text":"done"}}}
            {"method":"turn/completed","params":{"threadId":"t","turn":{"id":"u","status":"completed"}}}
            """.Replace("INVENTORY", inventory));
        using var writer = new StringWriter();
        var session = new Protocol(attempt, reader, writer);
        await session.InterruptAsync(default);
        Assert.Equal("done", await session.RunAsync(default));
        Assert.Contains("mcpServerStatus/list", writer.ToString());
        Assert.Contains(events, e => e.Text.Contains("building"));
        Assert.Contains(("Files", "add a"), events);
        Assert.Contains(("Error", "retry"), events);
        if (inventory.Contains("rates")) Assert.Contains(("MCP", "rates · fetch, list"), events);
        else Assert.DoesNotContain(events, row => row.Source == "MCP");
    }

    [Theory]
    [InlineData("readOnly", "on-request")]
    [InlineData("readOnly", null)]
    [InlineData(null, "never")]
    [InlineData("workspaceWrite", "never")]
    [InlineData("workspaceWrite", null)]
    public async Task RejectsIncompleteRoleConfirmation(string? sandbox, string? approval)
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()));
        var attempt = sandbox == "workspaceWrite"
            ? new Attempt(project, new WorkItem(project.Id, "Sample").Start(), _ => { }, (_, _) => { },
                (_, _) => throw new InvalidOperationException())
                { Profile = new AgentProfile { Name = "Builder", Instructions = "Implement",
                    Access = ProfileAccess.Workspace } }
            : Attempt.Analysis(project, "requirements");
        var thread = new
        {
            id = 2,
            result = new { thread = new { id = "a" }, sandbox = new { type = sandbox }, approvalPolicy = approval }
        };
        using var reader = new StringReader("{\"id\":1,\"result\":{}}\n" +
            System.Text.Json.JsonSerializer.Serialize(thread));
        using var writer = new StringWriter();
        var session = new Protocol(attempt, reader, writer);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunAsync(default));
        Assert.DoesNotContain("turn/start", writer.ToString());
    }

    [Theory]
    [InlineData("{}", "Turn ")]
    [InlineData("""{"status":"failed","error":{"message":"out of time"}}""", "out of time")]
    [InlineData("""{"status":"cancelled"}""", "Turn cancelled")]
    [InlineData("""{"status":"completed"}""", "returned no final answer")]
    public async Task RoleRequiresSuccessfulTurnAndFinalAnswer(string result, string reason)
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()));
        var attempt = new Attempt(project, new WorkItem(project.Id, "Sample").Start(), _ => { },
            (_, _) => { }, (_, _) => throw new InvalidOperationException())
        {
            Profile = new AgentProfile { Name = "Planner", Instructions = "Review" }
        };
        var turn = JsonNode.Parse(result)!;
        turn["id"] = "run";
        using var reader = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"a"},"sandbox":{"type":"readOnly"},"approvalPolicy":"never"}}
            {"id":3,"result":{"turn":{"id":"run"}}}
            {"method":"turn/completed","params":{"threadId":"a","turn":TURN}}
            """.Replace("TURN", turn.ToJsonString()));
        using var writer = new StringWriter();
        var session = new Protocol(attempt, reader, writer);
        var failure = await Assert.ThrowsAsync<TurnFailedException>(() => session.RunAsync(default));
        Assert.Contains(reason, failure.Message);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"name":"other"}""")]
    [InlineData("""{"name":"review"}""")]
    [InlineData("""{"name":"review","enabled":false}""")]
    [InlineData("""{"name":"review","enabled":true}""")]
    [InlineData("""{"name":"review","enabled":true,"path":" "}""")]
    [InlineData("""{"name":"review","enabled":true},{"name":"review","enabled":true}""")]
    public async Task UnavailableOrAmbiguousSkillStopsBeforeThreadCreation(string candidates)
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()));
        var attempt = new Attempt(project, new WorkItem(project.Id, "Sample").Start(), _ => { },
            (_, _) => { }, (_, _) => throw new InvalidOperationException())
        {
            Profile = new AgentProfile { Name = "Planner", Instructions = "Review", Skills = "review" }
        };
        using var reader = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"data":[{"skills":[CANDIDATES]}]}}
            """.Replace("CANDIDATES", candidates));
        using var writer = new StringWriter();
        var session = new Protocol(attempt, reader, writer);
        var failure = await Assert.ThrowsAsync<TurnFailedException>(() => session.RunAsync(default));
        Assert.Contains("review", failure.Message);
        Assert.DoesNotContain("thread/start", writer.ToString());
    }

    [Fact]
    public async Task IsolatesInterleavedItemsAndDeduplicatesUsage()
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()));
        var events = new List<(string Text, EventContext Context)>();
        IReadOnlyList<RateWindow> limits = [];
        var attempt = new Attempt(project, new WorkItem(project.Id, "Sample").Start(), _ => { }, (_, _) => { },
            (_, _) => throw new InvalidOperationException())
        {
            Progress = (_, text, context) => events.Add((text, context)), Limits = value => limits = value
        };
        const string usage = """
            {"method":"thread/tokenUsage/updated","params":{"threadId":"t","turnId":"u","tokenUsage":{"total":{"inputTokens":23,"cachedInputTokens":9,"outputTokens":6,"reasoningOutputTokens":3,"totalTokens":29}}}}
            """;
        var reader = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"t"}}}
            {"method":"item/agentMessage/delta","params":{"threadId":"t","turnId":"u","itemId":"1","delta":"Hi"}}
            {"id":3,"result":{"turn":{"id":"u"}}}
            {"id":4,"result":{"rateLimits":{"primary":{"usedPercent":45,"resetsAt":1800000000}}}}
            {"method":"item/agentMessage/delta","params":{"threadId":"t","turnId":"old","delta":"wrong"}}
            {"method":"item/agentMessage/delta","params":{"threadId":"t","turnId":"u","itemId":"2","delta":"Test"}}
            USAGE
            USAGE
            {"method":"item/completed","params":{"item":{"type":"fileChange","changes":[{"path":"file.cs","diff":"secret"}]}}}
            {"method":"turn/completed","params":{"threadId":"t","turn":{"id":"u","status":"completed"}}}
            """.Replace("USAGE", usage));
        await new Protocol(attempt, reader, new StringWriter()).RunAsync(CancellationToken.None);
        Assert.Equal(45, Assert.Single(limits).UsedPercent);
        Assert.Equal(["1", "2"], events.Take(2).Select(e => e.Context.ItemId));
        Assert.Equal(29, Assert.Single(events, e => e.Context.Kind == EventKind.Usage).Context.Total!.Total);
        Assert.Equal("file.cs", events.Last().Text);
        Assert.Equal(4, events.Count);
    }

    [Theory]
    [InlineData("Approve", "accept")]
    [InlineData("Decline", "decline")]
    public async Task ExchangesServerRequestsInPlace(string answer, string decision)
    {
        var question = new
        {
            id = "q", method = "item/tool/requestUserInput",
            @params = new { threadId = "a", turnId = "b", questions = new[] { new { id = "c", question = "Color?" } } }
        };
        var input = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"a"}}}
            {"id":3,"result":{"turn":{"id":"b"}}}
            {"method":"item/started","params":{"item":{"type":"commandExecution","command":"dir"}}}
            {"id":7,"method":"item/fileChange/requestApproval","params":{"threadId":"a","turnId":"b","reason":"write"}}
            QUESTION
            {"method":"item/agentMessage/delta","params":{"delta":"O"}}
            {"method":"item/completed","params":{"item":{"type":"agentMessage","text":"OK"}}}
            {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
            """.Replace("QUESTION", System.Text.Json.JsonSerializer.Serialize(question)));
        var output = new StringWriter();
        var project = new Project("Project", new RepositoryPath(Path.GetTempPath()));
        var task = new WorkItem(project.Id, "Test").Start().Attach("a");
        var log = new List<string>();
        var requests = new List<Block>();
        var attempt = new Attempt(project, task, id => Assert.Equal("a", id), (_, text) => log.Add(text),
            (kind, _) =>
            {
                requests.Add(kind);
                return Task.FromResult(kind == Block.Approval
                    ? HumanReply.Decide(answer == "Approve") : HumanReply.Answer("blue"));
            });
        var protocol = new Protocol(attempt, input, output);
        Assert.Equal("OK", await protocol.RunAsync(CancellationToken.None));
        Assert.Equal([Block.Approval, Block.Question], requests);
        Assert.Equal(["dir", "O", "OK"], log);
        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonNode.Parse(line)!).ToArray();
        Assert.Equal("thread/resume", lines[2]["method"]!.ToString());
        Assert.Equal("user", lines[2]["params"]!["approvalsReviewer"]!.ToString());
        Assert.Equal(decision, lines[4]["result"]!["decision"]!.ToString());
        Assert.Equal("blue", lines[5]["result"]!["answers"]!["c"]!["answers"]![0]!.ToString());
    }

    [Fact]
    public async Task FollowUpSendsOnlyTheNewGoalToTheResumedThread()
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()));
        var task = new WorkItem(project.Id, "Initial goal").Start().Attach("a").Complete("ok")
            .RequestChanges("Add tests");
        var input = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"a"}}}
            {"id":3,"result":{"turn":{"id":"b"}}}
            {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
            """);
        var writer = new StringWriter();
        var attempt = new Attempt(project, task, _ => { }, (_, _) => { },
            (_, _) => throw new InvalidOperationException());
        await new Protocol(attempt, input, writer).RunAsync(CancellationToken.None);
        Assert.Contains("thread/resume", writer.ToString());
        Assert.Contains("Add tests", writer.ToString());
        Assert.DoesNotContain("Initial goal", writer.ToString());
    }

    [Fact]
    public async Task FollowUpIncludesOnlyItsOwnImageWhenResuming()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var project = new Project("Local", new RepositoryPath(folder.FullName));
            var image = Path.Combine(folder.FullName, "follow.png");
            File.WriteAllBytes(image, [1, 2, 3]);
            var task = new WorkItem(project.Id, "Initial").WithAttachments(
                [TaskAttachment.Create(Path.Combine(folder.FullName, "missing.png"), [4])])
                .Start().Attach("a").Complete("ok").RequestChanges("Follow-up", [TaskAttachment.Create(image, [1, 2, 3])]);
            var reader = new StringReader("""
                {"id":1,"result":{}}
                {"id":2,"result":{"thread":{"id":"a"}}}
                {"id":3,"result":{"turn":{"id":"b"}}}
                {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
                """);
            var writer = new StringWriter();
            await new Protocol(new Attempt(project, task, _ => { }, (_, _) => { },
                (_, _) => throw new InvalidOperationException()), reader, writer).RunAsync(CancellationToken.None);
            Assert.Contains("data:image/png;base64,AQID", writer.ToString());
            var retry = task.Fail(Block.Interrupted, "stop").Start();
            Assert.Equal(image, Assert.Single(retry.FollowUpFiles).Path);
            Assert.Empty(retry.Complete("ok").RequestChanges("Text only").FollowUpFiles);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task SendsReferenceTextAndAnImageAsSeparateInputs()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var project = new Project("Local", new RepositoryPath(folder.FullName));
            var text = Path.Combine(folder.FullName, "spec.md");
            var image = Path.Combine(folder.FullName, "sample.png");
            File.WriteAllText(text, "Reference text");
            File.WriteAllBytes(image, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
            var task = new WorkItem(project.Id, "Read files").WithAttachments([
                TaskAttachment.Create(text, File.ReadAllBytes(text)),
                TaskAttachment.Create(image, File.ReadAllBytes(image))]).Start();
            var reader = new StringReader("""
                {"id":1,"result":{}}
                {"id":2,"result":{"thread":{"id":"a"}}}
                {"id":3,"result":{"turn":{"id":"b"}}}
                {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
                """);
            var writer = new StringWriter();
            var attempt = new Attempt(project, task, _ => { }, (_, _) => { },
                (_, _) => throw new InvalidOperationException());
            await new Protocol(attempt, reader, writer).RunAsync(CancellationToken.None);
            var turn = writer.ToString().Split(Environment.NewLine)[3];
            var inputs = JsonNode.Parse(turn)!["params"]!["input"]!.AsArray();
            Assert.Contains("Reference text", inputs[1]!["text"]!.ToString());
            Assert.StartsWith("data:image/png;base64,", inputs[2]!["url"]!.ToString());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task AnalysisRejectsAnUnrestrictedThreadBeforeSendingThePrompt()
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()));
        var reader = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"a"},"sandbox":{"type":"dangerFullAccess"},"approvalPolicy":"never"}}
            """);
        var writer = new StringWriter();
        var session = new Protocol(Attempt.Analysis(project, "requirements"), reader, writer);
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.RunAsync(CancellationToken.None));
        Assert.Contains("read-only", writer.ToString());
        Assert.DoesNotContain("turn/start", writer.ToString());
    }

    [Theory]
    [InlineData("other", "b")]
    [InlineData("a", "old")]
    public async Task RejectsRequestsOutsideTheActiveThreadAndTurn(string thread, string turn)
    {
        var request = new
        {
            id = 4, method = "item/commandExecution/requestApproval",
            @params = new { threadId = thread, turnId = turn, command = "dir" }
        };
        var input = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"a"}}}
            {"id":3,"result":{"turn":{"id":"b"}}}
            """ + Environment.NewLine + System.Text.Json.JsonSerializer.Serialize(request));
        var project = new Project("Project", new RepositoryPath(Path.GetTempPath()));
        var attempt = new Attempt(project, new WorkItem(project.Id, "Read"), _ => { }, (_, _) => { },
            (_, _) => throw new InvalidOperationException("Stale requests must never reach the operator."));
        var protocol = new Protocol(attempt, input, new StringWriter());
        await Assert.ThrowsAsync<InvalidDataException>(() => protocol.RunAsync(CancellationToken.None));
    }
}
