using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Inspects checkouts and coordinates reviewed Git operations.
/// </summary>
public interface IRepositoryOperations
{
    /// <summary>
    /// Surveys tracked source files without evaluating project build logic.
    /// </summary>
    /// <param name="project">
    /// Selected repository.
    /// </param>
    /// <param name="goal">
    /// Proposed change or question for impact ranking.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<string> SurveyAsync(Project project, string goal, CancellationToken token);

    /// <summary>
    /// Runs a reviewed project operation against an idle checkout.
    /// </summary>
    /// <param name="project">
    /// Current project settings.
    /// </param>
    /// <param name="request">
    /// Requested action and reviewed revisions.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<string> RepositoryAsync(Project project, RepositoryRequest request, CancellationToken token);

    /// <summary>
    /// Serializes local release previews and confirmed tags with scheduling and Git operations.
    /// </summary>
    /// <param name="id">
    /// Registered project.
    /// </param>
    /// <param name="bump">
    /// Requested version increment.
    /// </param>
    /// <param name="confirmed">
    /// Preview to tag, or null to inspect only.
    /// </param>
    /// <param name="token">
    /// User cancellation.
    /// </param>
    Task<ReleasePlan> ReleaseAsync(ProjectId id, ReleaseBump bump, ReleasePlan? confirmed, CancellationToken token);

    /// <summary>
    /// Inspects local changes or executes one explicitly confirmed operation.
    /// </summary>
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
    Task<GitReview> GitAsync(WorkItem item, GitAction action, GitReview? expected,
        CancellationToken token);
}
