using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Coordinates user-approved local services independently of WPF windows.
/// </summary>
internal interface IRunSession
{
    /// <summary>
    /// Finds the latest run for a named profile.
    /// </summary>
    /// <param name="root">
    /// Checkout approved for this service.
    /// </param>
    /// <param name="name">
    /// Profile name.
    /// </param>
    IRunHandle? Find(string root, string name);

    /// <summary>
    /// Reports session approval for automatic launches.
    /// </summary>
    /// <param name="root">
    /// Checkout approved for this service.
    /// </param>
    /// <param name="profile">
    /// Named command and local launch settings.
    /// </param>
    bool Armed(string root, LaunchProfile profile);

    /// <summary>
    /// Lists running and approved profiles for the selected checkout.
    /// </summary>
    /// <param name="root">
    /// Checkout approved for this service.
    /// </param>
    IEnumerable<LaunchProfile> Profiles(string root);

    /// <summary>
    /// Revokes every automatic launch approval.
    /// </summary>
    void DisarmAll();

    /// <summary>
    /// Grants or revokes session approval for automatic runs.
    /// </summary>
    /// <param name="root">
    /// Checkout approved for this service.
    /// </param>
    /// <param name="profile">
    /// Named command and local launch settings.
    /// </param>
    /// <param name="enabled">
    /// Whether automatic runs are allowed.
    /// </param>
    void Arm(string root, LaunchProfile profile, bool enabled);

    /// <summary>
    /// Restarts or stops a service under its existing approval.
    /// </summary>
    /// <param name="root">
    /// Checkout approved for this service.
    /// </param>
    /// <param name="profile">
    /// Named command and local launch settings.
    /// </param>
    /// <param name="launch">
    /// Whether a new instance should start.
    /// </param>
    /// <param name="approval">
    /// Optional automatic approval timestamp to recheck after stopping.
    /// </param>
    Task Change(string root, LaunchProfile profile, bool launch, DateTime? approval = null);

    /// <summary>
    /// Checks a profile without running it.
    /// </summary>
    /// <param name="root">
    /// Checkout approved for this service.
    /// </param>
    /// <param name="profile">
    /// Named command and local launch settings.
    /// </param>
    void Validate(string root, LaunchProfile profile);

    /// <summary>
    /// Polls an approved loopback endpoint until it accepts a connection or the process stops.
    /// </summary>
    /// <param name="run">
    /// Running service to observe.
    /// </param>
    /// <param name="token">
    /// Cancels polling when the preview closes.
    /// </param>
    Task<bool> ReadyAsync(IRunHandle run, CancellationToken token);

    /// <summary>
    /// Reconciles approved runs with committed task transitions.
    /// </summary>
    /// <param name="projects">
    /// Current project checkouts.
    /// </param>
    /// <param name="items">
    /// Latest task states.
    /// </param>
    void Observe(IReadOnlyList<Project> projects, WorkItem[] items);

    /// <summary>
    /// Disarms automatic launches and waits for every outstanding service cleanup.
    /// </summary>
    Task StopAll();

    /// <summary>
    /// Revokes automatic approvals and drains all running services.
    /// </summary>
    Task Shutdown();

    ILocalRunFactory Factory { get; }
    event Action<IRunHandle>? Started;
    string Notice { get; }
    System.Collections.Concurrent.ConcurrentDictionary<string, AcceptanceSuite> Suites { get; }
    int ArmedCount { get; }
    bool Busy { get; }
    bool Closing { get; }
    bool NeedsStop { get; }
    int Running { get; }
    IEnumerable<IRunHandle> Services { get; }
}
