using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Executes a single local request with bounded responses, no ambient credentials and no redirects.
/// </summary>
internal static class LocalInspector
{
    internal static async Task<string> SendAsync(SavedRequest spec, string bearer, CancellationToken token)
    {
        spec.Validate();
        using var client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false
        }) { MaxResponseContentBufferSize = ResponseLimit, Timeout = Deadline };
        if (bearer.Length != 0) client.DefaultRequestHeaders.Authorization = new("Bearer", bearer);
        if (spec.Method.StartsWith("MCP ", StringComparison.Ordinal))
            return await InspectTools(client, spec, token);
        var discover = spec.Method == "OpenAPI";
        using var request = new HttpRequestMessage(new HttpMethod(discover ? "GET" : spec.Method), spec.Address);
        if (!discover && spec.Body.Length > 0) request.Content = new StringContent(spec.Body, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, token);
        var body = await response.Content.ReadAsStringAsync(token);
        var status = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}\n";
        if (discover && response.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(body);
            var endpoints = doc.RootElement.GetProperty("paths").EnumerateObject()
                .SelectMany(p => p.Value.EnumerateObject().Select(o => (Method: o.Name.ToUpperInvariant(), Path: p.Name)))
                .Where(e => SavedRequest.Operations.Contains(e.Method) && e.Path.StartsWith('/'))
                .Select(e => $"{e.Method} {e.Path}");
            return status + string.Join('\n', endpoints);
        }
        try
        {
            using var doc = JsonDocument.Parse(body);
            return status + JsonSerializer.Serialize(doc.RootElement, _pretty);
        }
        catch (JsonException) { return status + body; }
    }

    private static async Task<string> InspectTools(HttpClient client, SavedRequest spec, CancellationToken token)
    {
        client.DefaultRequestHeaders.Add("Accept", "application/json, text/event-stream");
        var hello = await Call(1, "initialize", new
        {
            protocolVersion = Protocol, capabilities = new { }, clientInfo = new { name = "Selkie", version = ClientVersion }
        });
        client.DefaultRequestHeaders.Add("MCP-Protocol-Version", hello.GetProperty("protocolVersion").GetString());
        using var ready = await client.PostAsJsonAsync(spec.Address,
            new { jsonrpc = "2.0", method = "notifications/initialized" }, token);
        ready.EnsureSuccessStatusCode();
        var list = await Call(ListId, "tools/list", new { });
        if (spec.Method == "MCP list") return JsonSerializer.Serialize(list, _pretty);
        if (!list.GetProperty("tools").EnumerateArray().Any(t => t.GetProperty("name").GetString() == spec.Tool))
            throw new ArgumentException("Select MCP list and enter an advertised tool name.");
        using var input = JsonDocument.Parse(string.IsNullOrWhiteSpace(spec.Body) ? "{}" : spec.Body);
        if (input.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("Enter a JSON object.");
        var result = await Call(InvokeId, "tools/call", new { name = spec.Tool, arguments = input.RootElement });
        return JsonSerializer.Serialize(result, _pretty);

        async Task<JsonElement> Call(int id, string method, object parameters)
        {
            var rpc = new { id, jsonrpc = "2.0", method, @params = parameters };
            using var response = await client.PostAsJsonAsync(spec.Address, rpc, token);
            response.EnsureSuccessStatusCode();
            if (id == 1 && response.Headers.TryGetValues("Mcp-Session-Id", out var sessions))
                client.DefaultRequestHeaders.Add("Mcp-Session-Id", sessions.Single());
            var body = await response.Content.ReadAsStringAsync(token);
            return Decode(body, response.Content.Headers.ContentType?.MediaType == "text/event-stream", id);
        }
    }

    internal static JsonElement Decode(string body, bool events, int id)
    {
        var messages = events ? body.ReplaceLineEndings("\n").Split("\n\n")
            .Select(chunk => string.Join('\n', chunk.Split('\n').Where(s => s.StartsWith("data:", StringComparison.Ordinal))
                .Select(s => s["data:".Length..].TrimStart()))) : [body];
        foreach (var message in messages.Where(m => !string.IsNullOrWhiteSpace(m)))
        {
            using var doc = JsonDocument.Parse(message);
            var reply = doc.RootElement;
            if (!reply.TryGetProperty("id", out var key) || key.ValueKind != JsonValueKind.Number ||
                !key.TryGetInt32(out var value) || value != id) continue;
            if (reply.TryGetProperty("error", out var error)) throw new InvalidOperationException(error.ToString());
            return reply.GetProperty("result").Clone();
        }
        throw new InvalidDataException("Missing matching MCP response.");
    }

    private const int VersionParts = 3;
    private static readonly string ClientVersion =
        typeof(LocalInspector).Assembly.GetName().Version!.ToString(VersionParts);
    private static readonly JsonSerializerOptions _pretty = new() { WriteIndented = true };
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
    private const int ResponseLimit = 1024 * 1024;
    private const int ListId = 2;
    private const int InvokeId = 3;
    private const string Protocol = "2025-11-25";
}
