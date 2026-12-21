using System.Runtime.ExceptionServices;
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
internal sealed class AcceptanceVerifier(StackVerifier checks, IRunSession services) : IVerifier
{
    /// <inheritdoc/>
    public async Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        await checks.VerifyAsync(project, log, token);
        var root = project.Path.Value;
        if (!project.VerifyTests || !services.Suites.TryGetValue(root, out var suite)) return;
        await Replay(root, suite, services, log, () => services.Suites.GetValueOrDefault(root) == suite, token);
    }

    internal static async Task Replay(string root, AcceptanceSuite suite, IRunSession host,
        Action<string, string> log, Func<bool> enabled, CancellationToken token)
    {
        var running = new Stack<IRunHandle>();
        ExceptionDispatchInfo? failure = null;
        try
        {
            foreach (var profile in suite.Profiles)
            {
                CheckPermission();
                if (profile.Url.Length != 0) ServiceGroup.Available(new Uri(profile.Url).Port);
                var run = host.Factory.Start(root, profile);
                running.Push(run);
                log("Tests", $"Started {profile.Name}");
                if (profile.Url.Length != 0 && !await host.ReadyAsync(run, token))
                {
                    InspectRuntime();
                    token.ThrowIfCancellationRequested();
                    log("Tests", $"FAIL · {profile.Name} did not start.");
                    throw new TurnFailedException("Local service startup failed.");
                }
            }
            foreach (var spec in suite.Checks)
            {
                CheckPermission();
                try
                {
                    if (running.Any(run => !run.Running)) throw new InvalidOperationException("Service exited.");
                    await CheckAsync(spec, token);
                    InspectRuntime();
                    CheckPermission();
                }
                catch (Exception ex) when (!token.IsCancellationRequested && enabled())
                {
                    InspectRuntime();
                    log("Tests", $"FAIL · {spec.Name} · {ex.GetType().Name}");
                    throw new TurnFailedException($"Local check failed · {spec.Name}");
                }
                log("Tests", $"PASS · {spec.Name}");
            }
            if (suite.Browser != null)
            {
                CheckPermission();
                var result = await suite.Browser(token);
                InspectRuntime();
                CheckPermission();
                log("Tests", $"{(result.Passed ? "PASS" : "FAIL")} · {result.Evidence}");
                if (!result.Passed) throw new TurnFailedException("Browser acceptance failed.");
            }
            if (suite.MonitorRuntime)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), token);
                CheckPermission();
                InspectRuntime();
            }
        }
        catch (Exception error)
        {
            failure = ExceptionDispatchInfo.Capture(error);
        }

        var errors = new List<Exception>();
        foreach (var run in running)
        {
            try { await run.Stop(); }
            catch (Exception error)
            {
                var message = $"Could not stop {run.Profile.Name} · {error.GetType().Name}";
                errors.Add(new InvalidOperationException(message, error));
                try { log("Tests", message); }
                catch (Exception loggingError) { errors.Add(loggingError); }
            }
        }
        failure?.Throw();
        if (errors.Count > 0) throw new AggregateException("Inspect local service cleanup.", errors);

        void InspectRuntime()
        {
            if (!suite.MonitorRuntime) return;
            foreach (var run in running)
            {
                var cause = RuntimeEvidence.Describe(run.Output);
                if (cause.Length == 0 && run.Running) continue;
                if (cause.Length == 0) cause = "Service exited during verification.";
                var message = $"{run.Profile.Name} · {cause}";
                log("Tests", "FAIL · " + message);
                throw new TurnFailedException(message);
            }
        }

        void CheckPermission()
        {
            token.ThrowIfCancellationRequested();
            if (!enabled()) throw new InvalidOperationException("Acceptance suite disarmed.");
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
