using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Pins the exact ordered local commands and assertions approved for this desktop session.
/// </summary>
internal sealed class AcceptanceSuite
{
    internal Func<CancellationToken, Task<(bool Passed, string Evidence)>>? Browser { get; init; }
    internal bool MonitorRuntime { get; init; }
    internal required SavedRequest[] Checks { get; init; }
    internal required LaunchProfile[] Profiles { get; init; }
}
