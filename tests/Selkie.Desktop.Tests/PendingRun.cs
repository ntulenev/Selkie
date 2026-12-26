using Selkie.Abstractions;
using Selkie.App.Hosting;
using Selkie.Presentation;

namespace Selkie.Desktop.Tests;

internal sealed class PendingRun : ILocalRunFactory, IRunHandle
{
    public IRunHandle Start(string root, LaunchProfile profile)
    {
        Root = root;
        Profile = profile;
        _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return this;
    }

    public Task Stop()
    {
        Stopped.Add(Profile.Name);
        _completion.SetResult();
        return Task.CompletedTask;
    }

    internal List<string> Stopped { get; } = [];
    public ICredentialStore Credentials => throw new NotSupportedException();
    public string Output => "";
    public DateTime Started => DateTime.UtcNow;
    public string Root { get; private set; } = "";
    public LaunchProfile Profile { get; private set; } = new();
    public string Status => Running ? "Running" : "Stopped";
    public bool NeedsStop => Running;
    public bool Running => !Completion.IsCompleted;
    public string Url => "";
    public Task Completion => _completion.Task;
    private TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
