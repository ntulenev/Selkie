namespace Selkie.App.Views;

/// <summary>
/// Runs assertions against an approved page and preserves the exact last failure for replay.
/// </summary>
internal sealed class BrowserChecksViewModel
{
    internal static async Task<bool> Evaluate(string[] steps, Func<bool> sameOrigin,
        Func<string, Task<string>> execute, Action<bool, string> report, CancellationToken token)
    {
        var passed = true;
        foreach (var step in steps)
        {
            var script = BrowserChecks.Script(step);
            var matched = false;
            for (var attempt = 0; attempt < RETRIES; attempt++)
            {
                token.ThrowIfCancellationRequested();
                if (!sameOrigin())
                    throw new InvalidOperationException("Preview origin changed.");
                var result = await execute(script).WaitAsync(StepTimeout, token);
                if (result == "true") { matched = true; break; }
                await Task.Delay(RetryDelay, token);
            }
            report(matched, step);
            if (!matched) { passed = false; break; }
        }
        return passed;
    }

    internal string? FailedScenario { get; set; }
    internal string? FailedUrl { get; set; }
    private const int RETRIES = 20;
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);
    internal static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(6);
}
