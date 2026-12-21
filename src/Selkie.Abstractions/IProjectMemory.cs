using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Manages contextual project guidance and reviewed outcomes.
/// </summary>
public interface IProjectMemory : IBoardQueries
{
    /// <summary>
    /// Saves guidance and summary changes without overwriting newer task or project settings.
    /// </summary>
    /// <param name="change">
    /// Memory edits and original snapshots.
    /// </param>
    void SaveMemory(MemoryChange change);

    /// <summary>
    /// Previews the guidance from unsaved memory using the same context selection as execution.
    /// </summary>
    /// <param name="change">
    /// Proposed edits.
    /// </param>
    /// <param name="goal">
    /// Task or idea to rank relevant memories against.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<string> PreviewMemoryAsync(MemoryChange change, string goal, CancellationToken token);

    /// <summary>
    /// Previews the saved project notes and relevant checkout paths for a goal.
    /// </summary>
    /// <param name="id">
    /// Registered project.
    /// </param>
    /// <param name="goal">
    /// Task or planning topic.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<string> PreviewContextAsync(ProjectId id, string goal, CancellationToken token);
}
