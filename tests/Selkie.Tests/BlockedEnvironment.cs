using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Tests;

internal sealed class BlockedEnvironment : IEnvironmentProbe
{
    public Task<IReadOnlyList<HealthFinding>> InspectAsync(Project project, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<HealthFinding>>([new("CLI", "Install Codex first.", true)]);
}
