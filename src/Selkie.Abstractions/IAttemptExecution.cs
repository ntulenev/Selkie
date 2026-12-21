using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Prepares the checkout and runs a single coding attempt with the configured host services.
/// </summary>
public interface IAttemptExecution
{
    /// <summary>
    /// Runs project checks on a trusted checkout before release.
    /// </summary>
    /// <param name="project">
    /// Approved target repository.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<string> VerifyReleaseAsync(Project project, CancellationToken token);

    /// <summary>
    /// Checks the environment and resolves the checkout before the board records its base.
    /// </summary>
    /// <param name="project">
    /// Registered repository.
    /// </param>
    /// <param name="item">
    /// Running task.
    /// </param>
    /// <param name="dependencies">
    /// Accepted prerequisites.
    /// </param>
    /// <param name="log">
    /// Attempt log sink.
    /// </param>
    /// <param name="token">
    /// Session cancellation.
    /// </param>
    Task<(Project Project, string? Revision)> PrepareAsync(Project project, WorkItem item,
        IReadOnlyList<WorkItem> dependencies, Action<string, string> log, CancellationToken token);

    /// <summary>
    /// Routes the model and executes the workflow against the prepared checkout.
    /// </summary>
    /// <param name="attempt">
    /// Pinned inputs and board callbacks.
    /// </param>
    /// <param name="session">
    /// Current session status and inactivity timer.
    /// </param>
    /// <param name="token">
    /// Session cancellation.
    /// </param>
    Task<string> ExecuteAsync(Attempt attempt, IExecutionSession session, CancellationToken token);
}
