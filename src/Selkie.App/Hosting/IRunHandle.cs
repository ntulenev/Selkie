using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Reports the state of a single local service and controls its shutdown.
/// </summary>
internal interface IRunHandle
{
    /// <summary>
    /// Stops the process tree and waits for cleanup.
    /// </summary>
    Task Stop();

    string Output { get; }
    DateTime Started { get; }
    string Root { get; }
    LaunchProfile Profile { get; }
    string Status { get; }
    bool NeedsStop { get; }
    bool Running { get; }
    string Url { get; }
    Task Completion { get; }
}
