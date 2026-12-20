using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Runs a task in the user's repository and returns its final answer.
/// </summary>
public interface ICodingAgent
{
    /// <summary>
    /// Starts or resumes a coding session.
    /// </summary>
    /// <param name="attempt">
    /// Task and live callbacks.
    /// </param>
    /// <param name="token">
    /// Cancellation for this execution only.
    /// </param>
    Task<string> ExecuteAsync(Attempt attempt, CancellationToken token);
}
