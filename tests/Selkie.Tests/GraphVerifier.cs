using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Tests;

internal sealed class GraphVerifier(bool fail) : IVerifier
{
    public Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        Calls.Add((project.VerifyBuild, project.VerifyTests, project.Policy.CheckPreset));
        log("Verifier", "Recorded verification");
        if (fail) throw new TurnFailedException("Failed verification");
        return Task.CompletedTask;
    }

    internal List<(bool Build, bool Test, int Preset)> Calls { get; } = [];
}
