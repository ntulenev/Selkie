using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Creates and verifies the checkout for each isolated agent attempt.
/// </summary>
public interface IGitWorkspace
{
    /// <summary>
    /// Lists tracked paths without opening file contents.
    /// </summary>
    /// <param name="path">
    /// Project or active linked checkout.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<string[]> IndexAsync(RepositoryPath path, CancellationToken token);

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

    /// <summary>
    /// Ensures isolated prerequisites have clean, committed changes present in the receiving checkout.
    /// </summary>
    /// <param name="project">
    /// Parent repository.
    /// </param>
    /// <param name="recipient">
    /// Task to resume, or null for a merge into the project or a newly created branch.
    /// </param>
    /// <param name="dependencies">
    /// Completed prerequisites of the task.
    /// </param>
    /// <param name="token">
    /// Cancellation of the operation.
    /// </param>
    Task CheckDependenciesAsync(Project project, WorkItem? recipient, IReadOnlyList<WorkItem> dependencies,
        CancellationToken token);

    /// <summary>
    /// Inspects local changes or executes one explicitly confirmed operation.
    /// </summary>
    /// <param name="project">
    /// Registered project.
    /// </param>
    /// <param name="item">
    /// Task being reviewed.
    /// </param>
    /// <param name="action">
    /// Requested Git action.
    /// </param>
    /// <param name="expected">
    /// Previously inspected snapshot for write operations.
    /// </param>
    /// <param name="token">
    /// Cancellation requested by the user.
    /// </param>
    Task<GitReview> GitAsync(Project project, WorkItem item, GitAction action, GitReview? expected,
        CancellationToken token);
}
