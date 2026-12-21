using System.Diagnostics;
using System.IO;
using System.Text;

namespace Selkie.App.Hosting;

/// <summary>
/// Owns one noninteractive Windows PowerShell process and a bounded in-memory transcript.
/// </summary>
internal sealed class ShellSession : IDisposable
{
    internal ShellSession(string folder)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
            @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", "-" })
            start.ArgumentList.Add(arg);
        _shell = Process.Start(start) ?? throw new IOException("Unable to start PowerShell.");
        _shell.OutputDataReceived += (_, e) => Append(e.Data);
        _shell.ErrorDataReceived += (_, e) => Append(e.Data);
        _shell.BeginOutputReadLine();
        _shell.BeginErrorReadLine();
        Append(folder);
    }

    private void Append(string? text)
    {
        if (text == null) return;
        lock (_buffer)
        {
            _buffer.AppendLine(text);
            if (_buffer.Length > Limit) _buffer.Remove(0, _buffer.Length - Limit);
            _cache = null;
        }
    }

    internal async Task Send(string line)
    {
        if (_shell.HasExited) throw new InvalidOperationException("The terminal exited. Open another tab.");
        if (line.Any(char.IsControl)) throw new ArgumentException("Enter one PowerShell command at a time.");
        Append("PS> " + line);
        await _shell.StandardInput.WriteLineAsync(line);
        await _shell.StandardInput.FlushAsync();
    }

    internal string Transcript()
    {
        lock (_buffer) return _cache ??= _buffer.ToString();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        try { if (!_shell.HasExited) _shell.Kill(true); }
        catch (InvalidOperationException) { }
        finally { _shell.Dispose(); }
    }

    private const int Limit = 64000;
    private readonly Process _shell;
    private readonly StringBuilder _buffer = new();
    private string? _cache;
}
