using System.IO;
using System.Text;
using System.Text.Json;

namespace Selkie.Desktop.Tests;

// A real, disposable process speaking only the local test fixtures for Codex and LSP.
internal static class TestPeer
{
    [STAThread]
    internal static void Main(string[] args)
    {
        if (args is ["startup-exit"]) { DesktopLifetimeTests.RunEarlyExit(); return; }
        if (args is ["--version"] or ["login", "status"]) { Console.WriteLine("offline"); return; }
        if (args is ["sandbox", ..]) { Console.WriteLine(args.Last()); return; }
        if (args is ["symbols", var mode]) { Symbols(mode); return; }
        if (args is not ["app-server", "--listen", "stdio://"]) return;
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.Error.WriteLine("Local protocol fixture");
        while (Console.ReadLine() is { } line)
        {
            var request = JsonSerializer.Deserialize<JsonElement>(line);
            if (!request.TryGetProperty("id", out var id)) continue;
            var method = request.GetProperty("method").GetString();
            if (method == "account/rateLimits/read")
            {
                Console.WriteLine(JsonSerializer.Serialize(new { id, result = new { rateLimits = new { } } }));
                Console.WriteLine("""{"method":"account/rateLimits/updated","params":{"rateLimits":{}}}""");
                Console.WriteLine("""{"method":"turn/completed","params":{"threadId":"other","turn":{"id":"b"}}}""");
                Console.WriteLine("""{"method":"turn/completed","params":{"threadId":"a","turn":{"id":"old"}}}""");
                Console.WriteLine("""{"method":"item/completed","params":{"item":{"type":"commandExecution","status":"failed","exitCode":1}}}""");
                Console.WriteLine("""{"method":"item/completed","params":{"item":{"type":"fileChange","changes":[{"path":"file.cs"}]}}}""");
                Console.WriteLine("""{"method":"error","params":{"error":{"message":"temporary failure"}}}""");
                Console.WriteLine("""{"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"failed","error":{"message":"offline"}}}}""");
                continue;
            }
            if (method == "turn/interrupt") return;
            object result = method switch
            {
                "model/list" => new { data = new[] { new { id = "offline", isDefault = true } } },
                "config/read" => new { config = new { model = "offline" } },
                "thread/start" or "thread/resume" => new { thread = new { id = "a" } },
                "turn/start" => new { turn = new { id = "b" } },
                _ => new { }
            };
            Console.WriteLine(JsonSerializer.Serialize(new { id, result }));
            if (method != "turn/start") continue;
            if (line.Contains("limits-test")) continue;
            if (line.Contains("interrupted-test"))
            {
                Console.WriteLine("""{"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"interrupted"}}}""");
                continue;
            }
            if (line.Contains("wait-test")) continue;
            if (line.Contains("invalid-test")) { Console.WriteLine("{"); continue; }
            Console.WriteLine("""{"method":"item/completed","params":{"item":{"type":"agentMessage","text":"Local result"}}}""");
            Console.WriteLine("""{"method":"turn/completed","params":{"threadId":"a","turn":{"id":"b","status":"completed"}}}""");
        }
    }

    private static void Symbols(string mode)
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        void Send(string json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            output.Write(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"));
            output.Write(bytes);
            output.Flush();
        }
        while (true)
        {
            var header = "";
            while (!header.EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                var value = input.ReadByte();
                if (value < 0) return;
                header += (char)value;
            }
            var body = new byte[int.Parse(header.Split(':')[1])];
            input.ReadExactly(body);
            var request = JsonSerializer.Deserialize<JsonElement>(body);
            if (!request.TryGetProperty("method", out var method)) continue;
            if (method.GetString() == "initialize")
            {
                if (mode == "invalid")
                {
                    output.Write("Content-Length: 0\r\n\r\n"u8);
                    output.Flush();
                    continue;
                }
                Send("""{"method":"ready"}""");
                Send("""{"id":42,"method":"workspace/configuration"}""");
                Send("""{"id":99,"result":{}}""");
                Send("""{"id":1,"result":{}}""");
            }
            if (method.GetString() == "textDocument/didOpen")
            {
                var document = request.GetProperty("params").GetProperty("textDocument");
                var language = document.GetProperty("languageId").GetString();
                if (document.GetProperty("text").GetString() != "// Café " + language)
                    mode = "rejected";
            }
            if (method.GetString() == "textDocument/documentSymbol")
                Send(mode switch
                {
                    "rejected" => """{"id":2,"error":{}}""",
                    "empty" => """{"id":2,"result":null}""",
                    _ => """{"id":2,"result":[{"name":"Café"},{"name":"Run"}]}"""
                });
        }
    }
}
