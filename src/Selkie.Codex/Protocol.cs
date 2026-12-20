using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Workflows;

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
        if (attempt.Project.Policy.ListMcp)
        {
            var inventory = await CallAsync("mcpServerStatus/list", new { detail = "toolsAndAuthOnly" }, token);
            foreach (var server in inventory["data"]?.AsArray() ?? [])
            {
                if (server?["tools"] is not JsonObject tools) continue;
                attempt.Log("MCP", $"{server["name"]} · {string.Join(", ", tools.Select(tool => tool.Key))}");
            }
        }
        var profile = attempt.Profile;
        profile?.Validate();
        var skills = await ResolveSkillsAsync(token);
        var model = Prefer(profile?.Model ?? "", Prefer(task.Model, project.Model));
        var full = attempt.FullAccess;
        var workspace = attempt.Workspace;
        var thread = await CallAsync(attempt.Conversation == null ? "thread/start" : "thread/resume", new
        {
            threadId = attempt.Conversation, cwd = project.Path.Value, model, approvalsReviewer = "user",
            sandbox = attempt.ReadOnly ? "read-only" : full ? FULL_SANDBOX : workspace ? "workspace-write" : null,
            approvalPolicy = attempt.ReadOnly || full ? NO_APPROVAL_PROMPTS : workspace ? "on-request" : null
        }, token);
        if (attempt.ReadOnly && (thread["sandbox"]?["type"]?.ToString() != "readOnly" ||
            thread["approvalPolicy"]?.ToString() != NO_APPROVAL_PROMPTS))
            throw new InvalidOperationException("Codex did not confirm a read-only analysis session.");
        if (workspace && (thread["sandbox"]?["type"]?.ToString() != "workspaceWrite" ||
            thread["approvalPolicy"]?.ToString() != "on-request"))
            throw new InvalidOperationException("Codex did not confirm workspace access with human approvals.");
        if (full)
        {
            if (thread["sandbox"]?["type"]?.ToString() != FULL_POLICY ||
                thread["approvalPolicy"]?.ToString() != NO_APPROVAL_PROMPTS)
                throw new InvalidOperationException("Codex did not grant Full access. Check policy or edit this task.");
            attempt.Log("Codex", "Full access enabled for this task.");
        }
        _threadId = thread["thread"]!["id"]!.GetValue<string>();
        attempt.Thread(_threadId);

        var includeOriginal = profile != null || attempt.Conversation == null || task.FollowUp == null;
        var text = string.Join("\n\n", new[]
        {
            project.Policy.Standards.Apply(project.Instructions), task.Instructions, profile?.Instructions, attempt.StagePrompt,
            includeOriginal ? task.Title : null,
            includeOriginal ? task.Description : null, task.FollowUp,
            "Do not commit, merge or push without explicit user authorization. " +
            "When blocked on a human decision, use request_user_input."
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (attempt.AnalysisOnly) text = task.Title;
        var input = new List<object> { TextInput(text) };
        input.AddRange(skills);
        var files = includeOriginal ? task.Attachments.AsEnumerable() : [];
        foreach (var file in files.Concat(task.FollowUpFiles))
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
        var turn = await CallAsync("turn/start", new
        {
            threadId = _threadId, model, effort = Prefer(profile?.Effort ?? "", Prefer(task.Effort, project.Effort)),
            outputSchema = attempt.RequireVerdict ? _verdictSchema : null,
            input
        }, token);
        _turnId = turn["turn"]!["id"]!.GetValue<string>();
        if (attempt.Limits != null)
        {
            _limitsId = NextId();
            await SendAsync(new { id = _limitsId, method = "account/rateLimits/read", @params = new { } }, token);
        }
        while (true)
        {
            var message = _early.TryDequeue(out var pending) ? pending : await ReadAsync(token);
            var data = message["params"];
            if (message["method"]?.ToString() == "turn/completed" &&
                data?["threadId"]?.ToString() == _threadId && data["turn"]?["id"]?.ToString() == _turnId)
            {
                var completed = data["turn"]!;
                if (completed["status"]?.ToString() != "completed")
                    throw new TurnFailedException(completed["error"]?["message"]?.ToString()
                        ?? $"Turn {completed["status"]}");
                if (profile != null && string.IsNullOrWhiteSpace(_final))
                    throw new TurnFailedException($"{profile.Name} returned no final answer.");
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
        if (method == null)
        {
            if (_limitsId != null && message["id"]?.ToString() == _limitsId.ToString())
                attempt.Limits?.Invoke(Telemetry.Limits(message["result"]?["rateLimits"]));
            return;
        }
        var data = message["params"] ?? new JsonObject();
        if (method == "account/rateLimits/updated")
        {
            attempt.Limits?.Invoke(Telemetry.Limits(data["rateLimits"]));
            return;
        }
        if (_threadId != null && _turnId == null && message["id"] == null)
        {
            _early.Enqueue(message);
            return;
        }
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
        if (_threadId == null || _turnId == null ||
            data["turnId"] is { } turn && turn.ToString() != _turnId) return;
        var item = data["item"] ?? new JsonObject();
        var key = data["itemId"]?.ToString() ?? item["id"]?.ToString();
        switch (method)
        {
            case "thread/tokenUsage/updated" when data["threadId"] != null && data["turnId"] != null:
                if (Telemetry.Tokens(data["tokenUsage"]?["total"]) is { } counts && counts != _last)
                {
                    _last = counts;
                    Publish("Usage", $"Thread total {counts.Total:N0} tokens", EventKind.Usage, null, counts);
                }
                break;
            case "item/started" when item["type"]?.ToString() == "commandExecution":
                Publish("Command", item["command"]!.ToString(), EventKind.CommandStart, key);
                break;
            case "item/agentMessage/delta":
                AppendStream("Text", data["delta"]!.ToString(), key);
                break;
            case "item/commandExecution/outputDelta":
                AppendStream("Output", data["delta"]!.ToString(), key);
                break;
            case "item/completed" when item["type"]?.ToString() == "agentMessage":
                _final = item["text"]!.ToString();
                Publish("Agent", _final, EventKind.Message, key);
                break;
            case "item/completed" when item["type"]?.ToString() == "commandExecution":
                Publish("Command", $"{item["status"]} (exit {item["exitCode"]})\n{item["aggregatedOutput"]}",
                    EventKind.CommandEnd, key);
                break;
            case "item/completed" when item["type"]?.ToString() == "fileChange":
                if (item["changes"] is JsonArray changes)
                {
                    var paths = changes.OfType<JsonObject>().Select(change =>
                        $"{change["kind"]?["type"]} {change["path"]}".Trim());
                    Publish("Files", string.Join(Environment.NewLine, paths), EventKind.FileChange, key);
                }
                break;
            case "error":
                attempt.Log("Error", data["error"]?["message"]?.ToString() ?? data.ToString());
                break;
        }
    }

    private void Publish(string source, string text, EventKind kind, string? key, TokenCounts? total = null)
    {
        if (attempt.Progress == null) attempt.Log(source, text);
        else attempt.Progress(source, text, new EventContext
        {
            ThreadId = _threadId!, TurnId = _turnId!, ItemId = key, Kind = kind, Total = total,
            Role = attempt.Profile?.Name ?? (attempt.AnalysisOnly ? "Analysis" : "Standard"),
            Model = Prefer(attempt.Profile?.Model ?? "", Prefer(attempt.Item.Model, attempt.Project.Model)),
            Resumed = attempt.Conversation != null
        });
    }

    private void AppendStream(string source, string delta, string? key)
    {
        if (_streamSource != source || key != _streamItem) FlushStream();
        _streamItem = key;
        _streamSource = source;
        _stream.Append(delta);
        if (_clock.Elapsed >= _flushInterval) FlushStream();
    }

    private void FlushStream()
    {
        if (_stream.Length == 0) return;
        Publish(_streamSource, _stream.ToString(),
            _streamSource == "Text" ? EventKind.MessageDelta : EventKind.CommandOutput, _streamItem);
        _stream.Clear();
        _clock.Restart();
    }

    private async Task<List<object>> ResolveSkillsAsync(CancellationToken token)
    {
        var result = new List<object>();
        var names = attempt.Project.Policy.Standards.SkillNames()
            .Concat(attempt.Profile?.SkillNames() ?? []).Distinct().ToArray();
        if (names.Length == 0) return result;
        var response = await CallAsync("skills/list", new { cwds = new[] { attempt.Project.Path.Value } }, token);
        var skills = response["data"]!.AsArray().SelectMany(d => d!["skills"]!.AsArray()).ToArray();
        foreach (var name in names)
        {
            var matches = skills.Where(s => s?["name"]?.ToString() == name &&
                s["enabled"]?.GetValue<bool>() == true).ToArray();
            if (matches.Length != 1 || string.IsNullOrWhiteSpace(matches[0]!["path"]?.ToString()))
                throw new TurnFailedException($"Expected one enabled Codex skill named '{name}'.");
            result.Add(new { type = "skill", name, path = matches[0]!["path"]!.ToString() });
        }
        return result;
    }

    private static object TextInput(string text) => new { type = "text", text, text_elements = Array.Empty<object>() };

    private static string? Prefer(string value, string? fallback) =>
        !string.IsNullOrWhiteSpace(value) ? value.Trim() : string.IsNullOrWhiteSpace(fallback) ? null : fallback.Trim();

    private static readonly object _verdictSchema = new
    {
        type = "object",
        properties = new { passed = new { type = "boolean" }, summary = new { type = "string" } },
        required = new[] { "passed", "summary" },
        additionalProperties = false
    };
    private const string FULL_SANDBOX = "danger-full-access";
    private const string FULL_POLICY = "dangerFullAccess";
    private const string NO_APPROVAL_PROMPTS = "never";
    private static readonly TimeSpan _flushInterval = TimeSpan.FromMilliseconds(200);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly StringBuilder _stream = new();
    private string _streamSource = "";
    private readonly Queue<JsonNode> _early = new();
    private TokenCounts? _last;
    private int? _limitsId;
    private string? _streamItem;
    private string? _threadId;
    private string? _turnId;
    private string? _final;
}
