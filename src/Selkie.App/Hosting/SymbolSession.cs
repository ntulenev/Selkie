using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Selkie.Models.Projects;

namespace Selkie.App.Hosting;

/// <summary>
/// Queries an explicitly approved local symbol tool for one checkout file with bounded I/O and lifetime.
/// </summary>
internal static class SymbolSession
{
    internal static async Task<string> ReadAsync(string root, LanguageProfile profile, string file, CancellationToken token)
    {
        var folder = CheckoutFiles.Resolve(root, profile.Folder);
        var relative = Path.GetRelativePath(folder, file);
        var path = CheckoutFiles.Resolve(folder, relative);
        if (new FileInfo(path).Length > MaxBytes) throw new IOException("Choose a smaller source file.");
        var command = profile.Symbols.Trim();
        var tree = command.Equals("tree-sitter", StringComparison.OrdinalIgnoreCase);
        var start = new ProcessStartInfo
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (tree)
        {
            start.FileName = "tree-sitter";
            start.ArgumentList.Add("tags");
            start.ArgumentList.Add(path);
        }
        else
        {
            var end = command.StartsWith('"') ? command.IndexOf('"', 1) : command.IndexOf(' ');
            start.FileName = (end < 0 ? command : command[..end]).Trim('"');
            if (end >= 0) start.Arguments = command[(end + 1)..].Trim();
            if (string.IsNullOrWhiteSpace(start.FileName)) throw new ArgumentException("Choose a language server.");
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(_timeout);
        using var process = Process.Start(start) ?? throw new IOException("Could not start symbol lookup.");
        var ct = limit.Token;
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
        var input = process.StandardInput.BaseStream;
        var output = process.StandardOutput.BaseStream;
        try
        {
            if (tree)
            {
                process.StandardInput.Close();
                var buffer = new byte[MaxBytes];
                var count = await output.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
                if (count == buffer.Length) throw new IOException("Tree-sitter response too large.");
                await process.WaitForExitAsync(ct);
                if (process.ExitCode != 0) throw new IOException("Check tree-sitter tags and the installed grammar.");
                return Encoding.UTF8.GetString(buffer, 0, Math.Min(count, DisplayLimit));
            }
            var rootUri = new Uri(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar).AbsoluteUri;
            var uri = new Uri(path).AbsoluteUri;
            var text = await File.ReadAllTextAsync(path, ct);
            await Send(new { jsonrpc = Version, method = "initialize", id = 1,
                @params = new { processId = Environment.ProcessId, rootUri, capabilities = new { } } });
            await Reply(1);
            await Send(new { jsonrpc = Version, method = "initialized", @params = new { } });
            var languageId = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".cs" => "csharp", ".ts" => "typescript", ".tsx" => "typescriptreact",
                ".jsx" => "javascriptreact", ".js" or ".mjs" or ".cjs" => "javascript",
                ".py" => "python", ".rs" => "rust", ".kt" => "kotlin",
                _ => Path.GetExtension(path).TrimStart('.')
            };
            await Send(new { jsonrpc = Version, method = "textDocument/didOpen",
                @params = new { textDocument = new { uri, languageId, version = 1, text } } });
            await Send(new { jsonrpc = Version, method = "textDocument/documentSymbol", id = Symbols,
                @params = new { textDocument = new { uri } } });
            var result = await Reply(Symbols);
            if (result.ValueKind != JsonValueKind.Array) return "";
            return string.Join("\n", result.EnumerateArray().Take(MaxRows)
                .Select(s => s.GetProperty("name").GetString()).Select(n => n?[..Math.Min(n.Length, MaxName)]));
        }
        finally
        {
            if (!process.HasExited) process.Kill(true);
            await process.WaitForExitAsync(CancellationToken.None);
            try { await errors; } catch (OperationCanceledException) { }
        }

        async Task Send(object value)
        {
            var data = JsonSerializer.SerializeToUtf8Bytes(value);
            await input.WriteAsync(Encoding.ASCII.GetBytes($"Content-Length: {data.Length}\r\n\r\n"), ct);
            await input.WriteAsync(data, ct);
            await input.FlushAsync(ct);
        }

        async Task<JsonElement> Reply(int id)
        {
            for (var message = 0; message < MaxMessages; message++)
            {
                var response = await ReadMessage(output, ct);
                if (!response.TryGetProperty("id", out var key)) continue;
                if (response.TryGetProperty("method", out _))
                {
                    await Send(new { jsonrpc = Version, id = key, error = new { code = Unsupported, message = "Unsupported" } });
                    continue;
                }
                if (key.ValueKind != JsonValueKind.Number || key.GetInt32() != id) continue;
                if (response.TryGetProperty("result", out var result)) return result;
                throw new IOException("Language server rejected the symbol request.");
            }
            throw new IOException("Too many language server messages.");
        }
    }

    private static async Task<JsonElement> ReadMessage(Stream stream, CancellationToken token)
    {
        var header = new byte[HeaderLimit];
        for (var i = 0; i < header.Length; i++)
        {
            await stream.ReadExactlyAsync(header.AsMemory(i, 1), token);
            if (!header.AsSpan(0, i + 1).EndsWith("\r\n\r\n"u8)) continue;
            const string prefix = "Content-Length:";
            var line = Encoding.ASCII.GetString(header, 0, i + 1).Split('\n')
                .First(s => s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (!int.TryParse(line[prefix.Length..], out var size) || size is <= 0 or > MaxBytes) break;
            var data = new byte[size];
            await stream.ReadExactlyAsync(data, token);
            return JsonSerializer.Deserialize<JsonElement>(data);
        }
        throw new IOException("Invalid language server response.");
    }

    private const int MaxBytes = 1024 * 1024;
    private const int HeaderLimit = 4096;
    private const int DisplayLimit = 12000;
    private const int MaxMessages = 100;
    private const int MaxRows = 100;
    private const int MaxName = 120;
    private const int Symbols = 2;
    private const int Unsupported = -32601;
    private const string Version = "2.0";
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);
}
