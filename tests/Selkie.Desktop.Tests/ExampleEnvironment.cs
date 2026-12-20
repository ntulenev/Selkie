using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Desktop.Tests;

internal sealed class ExampleEnvironment : IEnvironmentProbe
{
    public Task<IReadOnlyList<HealthFinding>> InspectAsync(Project project, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<HealthFinding>>([
            new("Git", "Working tree found."),
            new("Worktrees", "Base commit and writable worktree location found."),
            new("Permissions", "Temporary write and removal succeeded."),
            new("Disk space", "31,024 MiB available."),
            new(".NET SDK", "Selected SDK 10.0.404."),
            new("Codex", "CLI responds."),
            new("Login", "Codex reports an active login."),
            new("Sandbox", "A restricted command returned the expected result.")
        ]);
}
