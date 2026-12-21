using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Routes project operations through the same scheduler reservation as task delivery.
/// </summary>
public sealed partial class BoardViewModel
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
    public Task<string> SurveyAsync(Project project, string goal, CancellationToken token) =>
        _board.SurveyAsync(project, goal, token);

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
    public Task<string> RepositoryAsync(Project project, RepositoryRequest request, CancellationToken token) =>
        _worker.RunAsync(() => _board.RepositoryAsync(project, request, token)).Unwrap();
}
