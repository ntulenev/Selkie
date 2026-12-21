using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Selkie.App.Hosting;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class InspectorTests
{
    [Theory]
    [InlineData("https://example.com/api")]
    [InlineData("http://user:pass@localhost:5000")]
    [InlineData("file:///C:/test")]
    public async Task RejectsNonLocalRequests(string address)
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            LocalInspector.SendAsync(new SavedRequest { Address = address }, "", default));
    }

    [Fact]
    public async Task CallsAdvertisedMcpToolOverLocalHttp()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var token = limit.Token;
        using var service = new TcpListener(IPAddress.Loopback, 0);
        service.Start();
        var url = $"http://{service.LocalEndpoint}/mcp";
        var inspector = LocalInspector.SendAsync(new SavedRequest
        {
            Address = url, Method = "MCP call", Tool = "get_rate", Body = """{"from":"USD","to":"GBP"}"""
        }, "", token);
        var exchanges = new (string Method, string Answer)[]
        {
            ("initialize", """{"id":1,"result":{"protocolVersion":"2025-11-25"}}"""),
            ("notifications/initialized", ""),
            ("tools/list", """{"id":2,"result":{"tools":[{"name":"get_rate"}]}}"""),
            ("tools/call", """{"id":3,"result":{"rate":0.781465}}""")
        };
        foreach (var (method, answer) in exchanges)
        {
            using var socket = await service.AcceptTcpClientAsync(token);
            await using var stream = socket.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII);
            Assert.Equal("POST /mcp HTTP/1.1", await reader.ReadLineAsync(token));
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (await reader.ReadLineAsync(token) is { Length: > 0 } header)
            {
                var parts = header.Split(':', 2);
                headers[parts[0]] = parts[1].Trim();
            }
            if (method != "initialize") Assert.Equal("lab", headers["Mcp-Session-Id"]);
            var chunked = headers.ContainsKey("Transfer-Encoding");
            var buffer = new StringBuilder();
            do
            {
                var size = chunked ? Convert.ToInt32(await reader.ReadLineAsync(token), 16)
                    : int.Parse(headers["Content-Length"]);
                if (size == 0) break;
                var chunk = new char[size];
                Assert.Equal(size, await reader.ReadBlockAsync(chunk, token));
                buffer.Append(chunk);
                if (chunked) await reader.ReadLineAsync(token);
            } while (chunked);
            using var json = JsonDocument.Parse(buffer.ToString());
            Assert.Equal(method, json.RootElement.GetProperty("method").GetString());
            if (method == "tools/call")
            {
                var input = json.RootElement.GetProperty("params");
                Assert.Equal("get_rate", input.GetProperty("name").GetString());
                Assert.Equal("GBP", input.GetProperty("arguments").GetProperty("to").GetString());
            }
            var status = answer == "" ? "202 Accepted" : "200 OK";
            var response = $"HTTP/1.1 {status}\r\nConnection: close\r\nMcp-Session-Id: lab\r\n" +
                $"Content-Type: application/json\r\nContent-Length: {answer.Length}\r\n\r\n{answer}";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response), token);
        }
        Assert.Contains("0.781465", await inspector);
    }

    [Fact]
    public void ReadsMatchingEventAndRejectsMismatchedResults()
    {
        var events = "data: {\"id\":1,\"result\":{}}\r\n\r\ndata: {\"id\":2,\"result\":42}\n\n";
        Assert.Equal(42, LocalInspector.Decode(events, true, 2).GetInt32());
        Assert.Throws<InvalidDataException>(() => LocalInspector.Decode(events, true, 3));
        Assert.Throws<InvalidOperationException>(() =>
            LocalInspector.Decode("{\"id\":1,\"error\":\"missing\"}", false, 1));
    }
}
