using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using System.Text.Json.Nodes;
using Xunit;

namespace Selkie.Tests;

public sealed class ProtocolTests
{
    [Theory]
    [InlineData("Approve", "accept")]
    [InlineData("Decline", "decline")]
    public async Task ExchangesServerRequestsInPlace(string answer, string decision)
    {
        var input = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"thread":{"id":"a"}}}
            {"id":3,"result":{"turn":{"id":"b"}}}
            {"method":"item/started","params":{"item":{"type":"commandExecution","command":"dir"}}}
            {"id":7,"method":"item/commandExecution/requestApproval","params":{"threadId":"a","command":"dir"}}
            {"id":"q","method":"item/tool/requestUserInput","params":{"threadId":"a","questions":[{"id":"c","question":"?"}]}}
            {"method":"item/agentMessage/delta","params":{"delta":"O"}}
            {"method":"item/completed","params":{"item":{"type":"agentMessage","text":"OK"}}}
            {"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}
            """);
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
}
