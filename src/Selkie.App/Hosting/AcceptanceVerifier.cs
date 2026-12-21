using Selkie.Abstractions;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Replays explicitly armed assertions after local tests on exactly the approved checkout.
/// </summary>
/// <param name="checks">
/// Standard build and test commands.
/// </param>
/// <param name="services">
/// Session-only snapshots of trusted requests.
/// </param>
internal sealed class AcceptanceVerifier(DotNetVerifier checks, IRunSession services) : IVerifier
{
    /// <inheritdoc/>
    public async Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        await checks.VerifyAsync(project, log, token);
        var root = project.Path.Value;
        if (!project.VerifyTests || !services.Suites.TryGetValue(root, out var suite)) return;
        foreach (var spec in suite)
        {
            token.ThrowIfCancellationRequested();
            if (services.Suites.GetValueOrDefault(root) != suite)
                throw new InvalidOperationException("Acceptance suite disarmed.");
            try { await CheckAsync(spec, token); }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                log("Tests", $"FAIL · {spec.Name} · {ex.GetType().Name}");
                throw new TurnFailedException($"Local check failed · {spec.Name}");
            }
            log("Tests", $"PASS · {spec.Name}");
        }
    }

    internal static async Task CheckAsync(SavedRequest spec, CancellationToken token)
    {
        var result = await LocalInspector.SendAsync(spec, "", token);
        if (!Matches(spec, result)) throw new TurnFailedException($"Failed assertion · {spec.Name}");
    }

    internal static bool Matches(SavedRequest spec, string result)
    {
        if (string.IsNullOrWhiteSpace(spec.Expect)) return false;
        if (spec.Method.StartsWith("MCP ", StringComparison.Ordinal))
        {
            using var json = System.Text.Json.JsonDocument.Parse(result);
            if (json.RootElement.TryGetProperty("isError", out var error) && error.GetBoolean()) return false;
        }
        else if (!result.StartsWith("HTTP 2", StringComparison.Ordinal)) return false;
        return result.Contains(spec.Expect, StringComparison.Ordinal);
    }
}
