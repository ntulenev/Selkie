using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Pins the exact ordered local commands and assertions approved for this desktop session.
/// </summary>
internal sealed class AcceptanceSuite
{
    internal required SavedRequest[] Checks { get; init; }
    internal required LaunchProfile[] Profiles { get; init; }
}
