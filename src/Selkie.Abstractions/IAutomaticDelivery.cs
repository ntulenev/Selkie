using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Commits eligible changes and checks the target branch after an authorized automatic merge.
/// </summary>
public interface IAutomaticDelivery
{
    /// <summary>
    /// Evaluates the completed checkout and returns the verified delivery outcome.
    /// </summary>
    /// <param name="project">
    /// Original target checkout.
    /// </param>
    /// <param name="review">
    /// Completed task awaiting acceptance.
    /// </param>
    /// <param name="dependencies">
    /// Accepted prerequisites.
    /// </param>
    /// <param name="reserve">
    /// Recheck settings and acquire exclusive Git access before the first write.
    /// </param>
    /// <param name="log">
    /// Attempt transcript.
    /// </param>
    /// <param name="token">
    /// Attempt cancellation.
    /// </param>
    Task<DeliveryOutcome> DeliverAsync(Project project, WorkItem review, IReadOnlyList<WorkItem> dependencies,
        Action reserve, Action<string, string> log, CancellationToken token);
}
