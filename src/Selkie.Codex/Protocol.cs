using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Codex;

/// <summary>
/// Sequential v2 JSON-RPC conversation with interleaved notifications and server requests.
/// </summary>
/// <param name="attempt">
/// Task and board callbacks.
/// </param>
/// <param name="reader">
/// Server output.
/// </param>
/// <param name="writer">
/// Server input.
/// </param>
internal sealed class Protocol(Attempt attempt, TextReader reader, TextWriter writer)
{
    internal async Task<string> RunAsync(CancellationToken token)
    {
        try { return await RunTurnAsync(token); }
        finally { FlushStream(); }
    }

    private async Task<string> RunTurnAsync(CancellationToken token)
    {
        var project = attempt.Project;
        var task = attempt.Item;
        await CallAsync("initialize", new
        {
            clientInfo = new { name = "selkie", title = "Selkie", version = Version },
            capabilities = new { experimentalApi = true }
        }, token);
        await SendAsync(new { method = "initialized" }, token);
        var model = Prefer(task.Model, project.Model);
        var thread = await CallAsync(task.ThreadId == null ? "thread/start" : "thread/resume", new
        {
            threadId = task.ThreadId, cwd = project.Path.Value, model, approvalsReviewer = "user"
        }, token);
        threadId = thread["thread"]!["id"]!.GetValue<string>();
        attempt.Thread(threadId);

        var text = string.Join("\n\n", new[]
        {
            project.Instructions, task.Instructions, task.Title, task.Description,
            "Do not commit, merge or push without explicit user authorization. " +
            "When blocked on a human decision, use request_user_input."
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var turn = await CallAsync("turn/start", new
        {
            threadId, model, effort = Prefer(task.Effort, project.Effort),
            input = new[] { new { type = "text", text, text_elements = Array.Empty<object>() } }
        }, token);
        turnId = turn["turn"]!["id"]!.GetValue<string>();
        while (true)
        {
            var message = earlyCompletion ?? await ReadAsync(token);
            earlyCompletion = null;
            var data = message["params"];
            if (message["method"]?.ToString() == "turn/completed" &&
                data?["threadId"]?.ToString() == threadId && data["turn"]?["id"]?.ToString() == turnId)
            {
                var completed = data["turn"]!;
                if (completed["status"]?.ToString() != "completed")
                    throw new TurnFailedException(completed["error"]?["message"]?.ToString()
                        ?? $"Turn {completed["status"]}");
                return final ?? "Turn completed without a final message.";
            }
            await HandleAsync(message, token);
        }
    }

    internal Task InterruptAsync(CancellationToken token) => turnId == null ? Task.CompletedTask :
        SendAsync(new { id = ++sequence, method = "turn/interrupt", @params = new { threadId, turnId } },
            token);

    private async Task<JsonNode> CallAsync(string method, object parameters, CancellationToken token)
    {
        var id = ++sequence;
        await SendAsync(new { id, method, @params = parameters }, token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(RequestTimeout);
        while (true)
        {
            var response = await ReadAsync(timeout.Token);
            if (response["method"] == null && response["id"]?.GetValue<int>() == id)
            {
                if (response["error"] is { } error) throw new IOException($"{method}: {error["message"]}");
                return response["result"] ?? throw new InvalidDataException($"Missing {method} result.");
            }
            if (method == "turn/start" && response["method"]?.ToString() == "turn/completed")
                earlyCompletion = response;
            else await HandleAsync(response, token);
        }
    }

    private async Task HandleAsync(JsonNode message, CancellationToken token)
    {
        var method = message["method"]?.ToString();
        if (method == null) return;
        var data = message["params"] ?? new JsonObject();
        if (method is not ("item/agentMessage/delta" or "item/commandExecution/outputDelta"))
            FlushStream();
        if (message["id"] is { } id)
        {
            var result = await RespondAsync(method, data).WaitAsync(token);
            await SendAsync(new { id, result }, token);
            return;
        }
        if (data["threadId"] is { } source && source.ToString() != threadId) return;
        var item = data["item"] ?? new JsonObject();
        switch (method)
        {
            case "item/started" when item["type"]?.ToString() == "commandExecution":
                attempt.Log("Command", item["command"]!.ToString());
                break;
            case "item/agentMessage/delta":
                AppendStream("Text", data["delta"]!.ToString());
                break;
            case "item/commandExecution/outputDelta":
                AppendStream("Output", data["delta"]!.ToString());
                break;
            case "item/completed" when item["type"]?.ToString() == "agentMessage":
                final = item["text"]!.ToString();
                attempt.Log("Agent", final);
                break;
            case "item/completed" when item["type"]?.ToString() == "commandExecution":
                attempt.Log("Command", $"{item["status"]} (exit {item["exitCode"]})\n{item["aggregatedOutput"]}");
                break;
            case "item/completed" when item["type"]?.ToString() == "fileChange":
                attempt.Log("Files", item["changes"]!.ToString());
                break;
            case "error":
                attempt.Log("Error", data["error"]?["message"]?.ToString() ?? data.ToString());
                break;
        }
    }

    private void AppendStream(string source, string delta)
    {
        if (streamSource != source) FlushStream();
        streamSource = source;
        stream.Append(delta);
        if (clock.Elapsed >= FlushInterval) FlushStream();
    }

    private void FlushStream()
    {
        if (stream.Length == 0) return;
        attempt.Log(streamSource, stream.ToString());
        stream.Clear();
        clock.Restart();
    }

    private async Task<object> RespondAsync(string method, JsonNode data)
    {
        if (data["threadId"]?.ToString() != threadId || threadId == null)
            throw new InvalidDataException($"Unexpected request for a different thread: {method}");
        switch (method)
        {
            case "item/commandExecution/requestApproval":
            case "item/fileChange/requestApproval":
                var operation = data["command"]?.ToString() ?? data["grantRoot"]?.ToString() ?? method;
                var decision = await attempt.Ask(Block.Approval, $"{operation}\n{data["reason"]}\n\n{data}");
                return new { decision = decision.Approved == true ? "accept" : "decline" };
            case "item/permissions/requestApproval":
                var permissions = data["permissions"] ?? throw new InvalidDataException("Missing permissions.");
                var grant = await attempt.Ask(Block.Approval, $"Grant for this turn?\n{data}");
                return new { permissions = grant.Approved == true ? permissions : new JsonObject(), scope = "turn" };
            case "item/tool/requestUserInput":
                var answers = new Dictionary<string, object>();
                foreach (var question in data["questions"]!.AsArray())
                {
                    if (question!["isSecret"]?.GetValue<bool>() == true)
                        throw new InvalidOperationException("Secret input is unsupported in saved transcripts.");
                    var options = question["options"]?.AsArray().Select(o => $"{o!["label"]} — {o["description"]}");
                    var prompt = $"{question["header"]}\n{question["question"]}\n{string.Join("\n", options ?? [])}";
                    var answer = await attempt.Ask(Block.Question, prompt);
                    answers.Add(question["id"]!.ToString(), new { answers = new[] { answer.Text } });
                }
                return new { answers };
            default:
                throw new NotSupportedException($"Unsupported Codex request: {method}. No access granted.");
        }
    }

    private async Task<JsonNode> ReadAsync(CancellationToken token)
    {
        var line = await reader.ReadLineAsync(token) ?? throw new IOException("Codex closed its output.");
        return JsonNode.Parse(line) ?? throw new InvalidDataException("Empty Codex message.");
    }

    private async Task SendAsync(object value, CancellationToken token)
    {
        await writer.WriteLineAsync(JsonSerializer.Serialize(value, Json).AsMemory(), token);
        await writer.FlushAsync(token);
    }

    private static string? Prefer(string value, string fallback) =>
        !string.IsNullOrWhiteSpace(value) ? value.Trim() : string.IsNullOrWhiteSpace(fallback) ? null : fallback.Trim();

    private static readonly string Version = typeof(Protocol).Assembly.GetName().Version!.ToString();
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(200);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly StringBuilder stream = new();
    private string streamSource = "";
    private JsonNode? earlyCompletion;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions Json = new()
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private int sequence;
    private string? threadId;
    private string? turnId;
    private string? final;
}
