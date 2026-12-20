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
            clientInfo = new { name = "selkie", title = "Selkie", version = _version },
            capabilities = new { experimentalApi = true }
        }, token);
        await SendAsync(new { method = "initialized" }, token);
        var model = Prefer(task.Model, project.Model);
        var thread = await CallAsync(task.ThreadId == null ? "thread/start" : "thread/resume", new
        {
            threadId = task.ThreadId, cwd = project.Path.Value, model, approvalsReviewer = "user"
        }, token);
        _threadId = thread["thread"]!["id"]!.GetValue<string>();
        attempt.Thread(_threadId);

        var text = string.Join("\n\n", new[]
        {
            project.Instructions, task.Instructions, task.Title, task.Description,
            "Do not commit, merge or push without explicit user authorization. " +
            "When blocked on a human decision, use request_user_input."
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var turn = await CallAsync("turn/start", new
        {
            threadId = _threadId, model, effort = Prefer(task.Effort, project.Effort),
            input = new[] { new { type = "text", text, text_elements = Array.Empty<object>() } }
        }, token);
        _turnId = turn["turn"]!["id"]!.GetValue<string>();
        while (true)
        {
            var message = _earlyCompletion ?? await ReadAsync(token);
            _earlyCompletion = null;
            var data = message["params"];
            if (message["method"]?.ToString() == "turn/completed" &&
                data?["threadId"]?.ToString() == _threadId && data["turn"]?["id"]?.ToString() == _turnId)
            {
                var completed = data["turn"]!;
                if (completed["status"]?.ToString() != "completed")
                    throw new TurnFailedException(completed["error"]?["message"]?.ToString()
                        ?? $"Turn {completed["status"]}");
                return _final ?? "Turn completed without a final message.";
            }
            await HandleAsync(message, token);
        }
    }

    internal Task InterruptAsync(CancellationToken token) => _turnId == null ? Task.CompletedTask :
        SendAsync(new { id = ++_sequence, method = "turn/interrupt",
            @params = new { threadId = _threadId, turnId = _turnId } },
            token);

    private async Task<JsonNode> CallAsync(string method, object parameters, CancellationToken token)
    {
        var id = ++_sequence;
        await SendAsync(new { id, method, @params = parameters }, token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(_requestTimeout);
        while (true)
        {
            var response = await ReadAsync(timeout.Token);
            if (response["method"] == null && response["id"]?.GetValue<int>() == id)
            {
                if (response["error"] is { } error) throw new IOException($"{method}: {error["message"]}");
                return response["result"] ?? throw new InvalidDataException($"Missing {method} result.");
            }
            if (method == "turn/start" && response["method"]?.ToString() == "turn/completed")
                _earlyCompletion = response;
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
            if (_threadId == null || data["threadId"]?.ToString() != _threadId ||
                _turnId != null && data["turnId"]?.ToString() != _turnId)
                throw new InvalidDataException($"Unexpected session for request: {method}");
            var result = await ServerRequests.RespondAsync(attempt, method, data).WaitAsync(token);
            await SendAsync(new { id, result }, token);
            return;
        }
        if (data["threadId"] is { } source && source.ToString() != _threadId) return;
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
                _final = item["text"]!.ToString();
                attempt.Log("Agent", _final);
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
        if (_streamSource != source) FlushStream();
        _streamSource = source;
        _stream.Append(delta);
        if (_clock.Elapsed >= _flushInterval) FlushStream();
    }

    private void FlushStream()
    {
        if (_stream.Length == 0) return;
        attempt.Log(_streamSource, _stream.ToString());
        _stream.Clear();
        _clock.Restart();
    }

    private async Task<JsonNode> ReadAsync(CancellationToken token)
    {
        var line = await reader.ReadLineAsync(token) ?? throw new IOException("Codex closed its output.");
        return JsonNode.Parse(line) ?? throw new InvalidDataException("Empty Codex message.");
    }

    private async Task SendAsync(object value, CancellationToken token)
    {
        await writer.WriteLineAsync(JsonSerializer.Serialize(value, _json).AsMemory(), token);
        await writer.FlushAsync(token);
    }

    private static string? Prefer(string value, string fallback) =>
        !string.IsNullOrWhiteSpace(value) ? value.Trim() : string.IsNullOrWhiteSpace(fallback) ? null : fallback.Trim();

    private static readonly string _version = typeof(Protocol).Assembly.GetName().Version!.ToString();
    private static readonly TimeSpan _flushInterval = TimeSpan.FromMilliseconds(200);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly StringBuilder _stream = new();
    private string _streamSource = "";
    private JsonNode? _earlyCompletion;
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions _json = new()
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private int _sequence;
    private string? _threadId;
    private string? _turnId;
    private string? _final;
}
