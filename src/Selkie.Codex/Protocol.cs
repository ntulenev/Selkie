using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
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
    : AppServerSession<string>(reader, writer)
{
    internal override async Task<string> RunAsync(CancellationToken token)
    {
        try { return await RunTurnAsync(token); }
        finally { FlushStream(); }
    }

    private async Task<string> RunTurnAsync(CancellationToken token)
    {
        var project = attempt.Project;
        var task = attempt.Item;
        await InitializeAsync(token);
        var model = Prefer(task.Model, project.Model);
        var thread = await CallAsync(task.ThreadId == null ? "thread/start" : "thread/resume", new
        {
            threadId = task.ThreadId, cwd = project.Path.Value, model, approvalsReviewer = "user",
            sandbox = attempt.ReadOnly ? "read-only" : task.FullAccess ? FULL_SANDBOX : null,
            approvalPolicy = attempt.ReadOnly || task.FullAccess ? NO_APPROVAL_PROMPTS : null
        }, token);
        if (attempt.ReadOnly && (thread["sandbox"]?["type"]?.ToString() != "readOnly" ||
            thread["approvalPolicy"]?.ToString() != NO_APPROVAL_PROMPTS))
            throw new InvalidOperationException("Codex did not confirm a read-only analysis session.");
        if (task.FullAccess)
        {
            if (thread["sandbox"]?["type"]?.ToString() != FULL_POLICY ||
                thread["approvalPolicy"]?.ToString() != NO_APPROVAL_PROMPTS)
                throw new InvalidOperationException("Codex did not grant Full access. Check policy or edit this task.");
            attempt.Log("Codex", "Full access enabled for this task.");
        }
        _threadId = thread["thread"]!["id"]!.GetValue<string>();
        attempt.Thread(_threadId);

        var includeOriginal = task.ThreadId == null || task.FollowUp == null;
        var text = string.Join("\n\n", new[]
        {
            project.Instructions, task.Instructions, includeOriginal ? task.Title : null,
            includeOriginal ? task.Description : null, task.FollowUp,
            "Do not commit, merge or push without explicit user authorization. " +
            "When blocked on a human decision, use request_user_input."
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (attempt.ReadOnly) text = task.Title;
        var input = new List<object> { TextInput(text) };
        if (includeOriginal)
        {
            foreach (var file in task.Attachments)
            {
                if (new FileInfo(file.Path).Length > TaskAttachment.MAX_BYTES)
                    throw new InvalidDataException($"Attachment too large: {file.Name}");
                var bytes = await File.ReadAllBytesAsync(file.Path, token);
                file.Verify(bytes);
                if (file.ImageType is { } type)
                    input.Add(new { type = "image",
                        url = $"data:image/{type};base64,{Convert.ToBase64String(bytes)}" });
                else input.Add(TextInput($"Attached reference file {file.Name}:\n{Encoding.UTF8.GetString(bytes)}"));
            }
        }
        var turn = await CallAsync("turn/start", new
        {
            threadId = _threadId, model, effort = Prefer(task.Effort, project.Effort),
            input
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

    internal override Task InterruptAsync(CancellationToken token) => _turnId == null ? Task.CompletedTask :
        SendAsync(new { id = NextId(), method = "turn/interrupt",
            @params = new { threadId = _threadId, turnId = _turnId } },
            token);

    protected override async Task HandleAsync(JsonNode message, CancellationToken token)
    {
        var method = message["method"]?.ToString();
        if (method == null) return;
        if (method == "turn/completed" && _threadId != null && _turnId == null)
        {
            _earlyCompletion = message;
            return;
        }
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

    private static object TextInput(string text) => new { type = "text", text, text_elements = Array.Empty<object>() };

    private static string? Prefer(string value, string fallback) =>
        !string.IsNullOrWhiteSpace(value) ? value.Trim() : string.IsNullOrWhiteSpace(fallback) ? null : fallback.Trim();

    private const string FULL_SANDBOX = "danger-full-access";
    private const string FULL_POLICY = "dangerFullAccess";
    private const string NO_APPROVAL_PROMPTS = "never";
    private static readonly TimeSpan _flushInterval = TimeSpan.FromMilliseconds(200);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly StringBuilder _stream = new();
    private string _streamSource = "";
    private JsonNode? _earlyCompletion;
    private string? _threadId;
    private string? _turnId;
    private string? _final;
}
