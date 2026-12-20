using Xunit;

namespace Selkie.Tests;

internal sealed class LiveCodexAttribute : FactAttribute
{
    public LiveCodexAttribute()
    {
        if (Environment.GetEnvironmentVariable("SELKIE_LIVE") != "1")
            Skip = "Set SELKIE_LIVE=1 to run authenticated Codex checks.";
    }
}
