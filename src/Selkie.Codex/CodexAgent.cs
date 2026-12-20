using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;

namespace Selkie.Codex;

/// <summary>Local CLI launcher settings.</summary>
public sealed class CodexOptions
{
    public string Executable { get; set; } = "codex";
}

/// <summary>Owns one isolated stdio App Server process per attempt.</summary>
public sealed class CodexAgent : ICodingAgent
{
    /// <summary>Uses the local Codex installation and its existing authentication.</summary>
    /// <param name="options">CLI executable.</param>
    /// <param name="logger">Process diagnostics.</param>
    public CodexAgent(IOptions<CodexOptions> options, ILogger<CodexAgent> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        this.logger = logger;
        executable = options.Value.Executable;
    }

    /// <inheritdoc/>
    public async Task<string> ExecuteAsync(Attempt attempt, CancellationToken token)
    {
        var utf8 = new UTF8Encoding(false);
        var start = new ProcessStartInfo(executable, "app-server --listen stdio://")
        {
            WorkingDirectory = attempt.Project.Path, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        using var process = Process.Start(start) ?? throw new IOException("Unable to start Codex.");
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { } line) logger.LogDebug("Codex stderr: {Diagnostic}", line);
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
                    using var grace = new CancellationTokenSource(ExitTimeout);
                    if (token.IsCancellationRequested) await session.InterruptAsync(grace.Token);
                    process.StandardInput.Close();
                    await process.WaitForExitAsync(grace.Token);
                }
                catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException)
                {
                    logger.LogDebug(e, "Closing Codex process");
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

    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(2);
    private readonly ILogger<CodexAgent> logger;
    private readonly string executable;
}
