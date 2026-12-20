using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;

namespace Selkie.Codex;

/// <summary>
/// Owns one isolated stdio App Server process per attempt.
/// </summary>
public sealed class CodexAgent : ICodingAgent
{
    /// <summary>
    /// Uses the local Codex installation and its existing authentication.
    /// </summary>
    /// <param name="options">
    /// CLI executable.
    /// </param>
    /// <param name="logger">
    /// Process diagnostics.
    /// </param>
    public CodexAgent(IOptions<CodexOptions> options, ILogger<CodexAgent> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _executable = options.Value.Executable;
    }

    /// <inheritdoc/>
    public async Task<string> ExecuteAsync(Attempt attempt, CancellationToken token)
    {
        var utf8 = new UTF8Encoding(false);
        var start = new ProcessStartInfo(_executable, "app-server --listen stdio://")
        {
            WorkingDirectory = attempt.Project.Path.Value, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        using var process = Process.Start(start) ?? throw new IOException("Unable to start Codex.");
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { } line) _logger.LogDebug("Codex stderr: {Diagnostic}", line);
        };
        process.BeginErrorReadLine();
        var session = new Protocol(attempt, process.StandardOutput, process.StandardInput);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            process.Exited += OnExit;
            process.EnableRaisingEvents = true;
            return await session.RunAsync(lifetime.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new IOException(process.HasExited
                ? $"Codex exited unexpectedly (code {process.ExitCode})."
                : "Codex did not respond in time.");
        }
        finally
        {
            process.Exited -= OnExit;
            if (!process.HasExited)
            {
                try
                {
                    using var grace = new CancellationTokenSource(_exitTimeout);
                    if (token.IsCancellationRequested) await session.InterruptAsync(grace.Token);
                    process.StandardInput.Close();
                    await process.WaitForExitAsync(grace.Token);
                }
                catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException)
                {
                    _logger.LogDebug(e, "Closing Codex process");
                }
                finally
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                }
            }
        }

        void OnExit(object? sender, EventArgs e)
        {
            try { lifetime.Cancel(); }
            catch (ObjectDisposedException) { /* Process exited during disposal. */ }
        }
    }

    private static readonly TimeSpan _exitTimeout = TimeSpan.FromSeconds(2);
    private readonly ILogger<CodexAgent> _logger;
    private readonly string _executable;
}
