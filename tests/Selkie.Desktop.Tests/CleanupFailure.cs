using Selkie.Abstractions;
using Selkie.App.Hosting;
using Selkie.Presentation;

namespace Selkie.Desktop.Tests;

internal sealed class CleanupFailure(List<string> stops) : ILocalRunFactory, IRunHandle
{
    public IRunHandle Start(string root, LaunchProfile profile) =>
        new CleanupFailure(stops) { Profile = profile, Root = root };

    public Task Stop()
    {
        stops.Add(Profile.Name);
        return Task.FromException(new InvalidOperationException("Failed stop"));
    }

    public ICredentialStore Credentials => throw new NotSupportedException();
    public string Output => "";
    public DateTime Started => DateTime.UtcNow;
    public string Root { get; init; } = "";
    public LaunchProfile Profile { get; init; } = new();
    public string Status => "Running";
    public bool NeedsStop => true;
    public bool Running => true;
    public string Url => "";
    public Task Completion => Task.CompletedTask;
}
