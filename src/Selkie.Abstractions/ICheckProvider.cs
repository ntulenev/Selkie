using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Executes only the repository checks explicitly chosen by the operator.
/// </summary>
public interface ICheckProvider
{
    /// <summary>
    /// Runs configured checks in the task checkout and rejects a failed build or test.
    /// </summary>
    /// <param name="project">
    /// Effective working directory and check settings.
    /// </param>
    /// <param name="log">
    /// Attempt transcript.
    /// </param>
    /// <param name="token">
    /// Task cancellation.
    /// </param>
    Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token);
}
