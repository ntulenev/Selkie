using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Xunit;

namespace Selkie.Tests;

internal sealed class LiveCodexAttribute : FactAttribute
{
    public LiveCodexAttribute()
    {
        if (Environment.GetEnvironmentVariable("SELKIE_LIVE") != "1")
            Skip = "Set SELKIE_LIVE=1 to run two authenticated Codex turns.";
    }
}
