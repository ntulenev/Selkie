using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Tests;

internal sealed class DeliveryVerifier(string root, bool success) : IVerifier
{
    public Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        if (!success && project.Path.Value == root) throw new TurnFailedException("Target verification failed");
        return Task.CompletedTask;
    }
}
