using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Registers repositories and changes project settings.
/// </summary>
public interface IProjectCommands : IBoardQueries
{
    /// <summary>
    /// Initializes a local repository and registers it with an optional unsent idea.
    /// </summary>
    /// <param name="project">
    /// New project settings.
    /// </param>
    /// <param name="idea">
    /// Initial discussion draft.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task CreateProjectAsync(Project project, Idea? idea, CancellationToken token);

    /// <summary>
    /// Validates the worktree and saves its execution defaults.
    /// </summary>
    /// <param name="project">
    /// Proposed settings.
    /// </param>
    /// <param name="original">
    /// Snapshot used to open the editor, when checking for concurrent changes.
    /// </param>
    void Save(Project project, Project? original = null);

    /// <summary>
    /// Changes only the queue state of the current project.
    /// </summary>
    /// <param name="id">
    /// Project whose queue is changing.
    /// </param>
    /// <param name="paused">
    /// Whether to suspend automatic starts.
    /// </param>
    void SetQueuePaused(ProjectId id, bool paused);
}
