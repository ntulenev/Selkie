using System.Diagnostics;
using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Runs fixed .NET SDK commands under the current Windows user with bounded output and time.
/// </summary>
public sealed class DotNetVerifier : IVerifier
{
    /// <inheritdoc/>
    public async Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        if (project.VerifyBuild) await Run("build");
        if (project.VerifyTests) await Run("test");

        async Task Run(string verb)
        {
            token.ThrowIfCancellationRequested();
            log("Verification", $"dotnet {verb}");
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = project.Path.Value, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
            };
            // Reusable MSBuild workers can inherit the pipes and delay EOF long after dotnet exits.
            start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
            start.ArgumentList.Add(verb);
            start.ArgumentList.Add("--nologo");
            using var process = Process.Start(start) ?? throw new IOException("Unable to run the .NET SDK.");
            process.StandardInput.Close();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(_limit);
            try
            {
                var output = TailAsync(process.StandardOutput, timeout.Token);
                var errors = TailAsync(process.StandardError, timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                log("Verification", $"{await output}{Environment.NewLine}{await errors}".Trim());
                if (process.ExitCode != 0)
                    throw new TurnFailedException(
                        $"dotnet {verb} failed (exit {process.ExitCode}). See execution log.");
                log("Verification", $"dotnet {verb} passed");
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                token.ThrowIfCancellationRequested();
                throw new TimeoutException($"dotnet {verb} exceeded {_limit.TotalMinutes} minutes.");
            }
        }
    }

    private static async Task<string> TailAsync(StreamReader stream, CancellationToken token)
    {
        var buffer = new char[BUFFER_SIZE];
        var text = new System.Text.StringBuilder();
        while (await stream.ReadAsync(buffer.AsMemory(), token) is var length && length > 0)
        {
            text.Append(buffer, 0, length);
            if (text.Length > OUTPUT_LIMIT) text.Remove(0, text.Length - OUTPUT_LIMIT);
        }
        return text.ToString();
    }

    private const int BUFFER_SIZE = 4096;
    private const int OUTPUT_LIMIT = 65536;
    private static readonly TimeSpan _limit = TimeSpan.FromMinutes(15);
}
