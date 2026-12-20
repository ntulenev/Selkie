using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Inspects the configured local tools and checkout without starting a model turn.
/// </summary>
public interface IEnvironmentProbe
{
    /// <summary>
    /// Returns actionable findings for the selected repository.
    /// </summary>
    /// <param name="project">
    /// Checkout and required checks.
    /// </param>
    /// <param name="token">
    /// Cancellation of the inspection.
    /// </param>
    Task<IReadOnlyList<HealthFinding>> InspectAsync(Project project, CancellationToken token);
}
