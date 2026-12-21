using Selkie.Abstractions;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Creates a new monitored process per launch, restore or acceptance check.
/// </summary>
/// <param name="credentials">
/// Windows credential provider for this desktop session.
/// </param>
internal sealed class LocalRunFactory(ICredentialStore credentials) : ILocalRunFactory
{
    /// <inheritdoc/>
    public IRunHandle Start(string root, LaunchProfile profile)
    {
        var run = new LocalRun(root, profile, Credentials);
        run.Start();
        return run;
    }

    public ICredentialStore Credentials { get; } = credentials;
}
