using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Creates and verifies the checkout for each isolated agent attempt.
/// </summary>
public interface IGitWorkspace
{
    /// <summary>
    /// Creates the task branch once or verifies its original linked checkout before resuming.
    /// </summary>
    /// <param name="project">
    /// Registered source repository.
    /// </param>
    /// <param name="item">
    /// Isolated task.
    /// </param>
    /// <param name="token">
    /// Cancellation of the running attempt.
    /// </param>
    Task<(RepositoryPath Path, string Revision)> PrepareAsync(Project project, WorkItem item, CancellationToken token);
}
