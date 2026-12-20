using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Tests;

internal sealed class RetryVerifier(bool recover) : IVerifier
{
    public Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        log("Verification", "CS1002 fixture");
        if (++Calls == 1 || !recover) throw new TurnFailedException("Failed build");
        return Task.CompletedTask;
    }

    internal int Calls { get; private set; }
}
