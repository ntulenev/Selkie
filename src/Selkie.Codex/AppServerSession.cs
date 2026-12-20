using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Selkie.Codex;

/// <summary>
/// Shared initialization and framed stdio calls for metadata and coding sessions.
/// </summary>
/// <param name="reader">
/// Server output.
/// </param>
/// <param name="writer">
/// Server input.
/// </param>
internal abstract class AppServerSession<T>(TextReader reader, TextWriter writer)
{
    internal abstract Task<T> RunAsync(CancellationToken token);
    internal virtual Task InterruptAsync(CancellationToken token) => Task.CompletedTask;

    protected async Task InitializeAsync(CancellationToken token)
    {
        await CallAsync("initialize", new
        {
            clientInfo = new { name = "selkie", title = "Selkie", version = _version },
            capabilities = new { experimentalApi = true }
        }, token);
        await SendAsync(new { method = "initialized" }, token);
    }

    protected virtual Task HandleAsync(JsonNode message, CancellationToken token)
    {
        if (message["id"] != null) throw new InvalidDataException("Unexpected Codex request during model discovery.");
        return Task.CompletedTask;
    }

    protected async Task<JsonNode> CallAsync(string method, object parameters, CancellationToken token)
    {
        var id = NextId();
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
            await HandleAsync(response, token);
        }
    }

    protected async Task<JsonNode> ReadAsync(CancellationToken token)
    {
        var line = await reader.ReadLineAsync(token) ?? throw new IOException("Codex closed its output.");
        return JsonNode.Parse(line) ?? throw new InvalidDataException("Empty Codex message.");
    }

    protected async Task SendAsync(object value, CancellationToken token)
    {
        await writer.WriteLineAsync(JsonSerializer.Serialize(value, _json).AsMemory(), token);
        await writer.FlushAsync(token);
    }

    protected int NextId() => ++_sequence;

    private static readonly string _version = typeof(Protocol).Assembly.GetName().Version!.ToString();
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions _json = new()
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private int _sequence;
}
