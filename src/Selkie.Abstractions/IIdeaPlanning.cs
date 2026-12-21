using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Discusses project ideas and turns proposals into tasks.
/// </summary>
public interface IIdeaPlanning : IBoardQueries
{
    /// <summary>
    /// Lists saved ideas for one repository.
    /// </summary>
    /// <param name="project">
    /// Owning project.
    /// </param>
    IReadOnlyList<Idea> Ideas(ProjectId project);

    /// <summary>
    /// Saves the current edit without creating tasks.
    /// </summary>
    /// <param name="idea">
    /// Current draft and revision.
    /// </param>
    Idea SaveIdea(Idea idea);

    /// <summary>
    /// Runs a restricted discussion or planning turn and saves the result.
    /// </summary>
    /// <param name="idea">
    /// Current saved conversation.
    /// </param>
    /// <param name="workflows">
    /// Allowed workflow suggestions for planning, or null for discussion.
    /// </param>
    /// <param name="token">
    /// User cancellation.
    /// </param>
    Task<Idea> DiscussAsync(Idea idea, IReadOnlyDictionary<string, Workflow>? workflows, CancellationToken token);

    /// <summary>
    /// Converts one reviewed proposal to a batch and consumes that proposal once.
    /// </summary>
    /// <param name="idea">
    /// Reviewed idea with its current revision.
    /// </param>
    /// <param name="start">
    /// Whether to enable scheduling and resume this project.
    /// </param>
    /// <param name="fullAccessRows">
    /// One-based task numbers explicitly granted access by the user for this approval only.
    /// </param>
    Idea ApproveIdea(Idea idea, bool start, IReadOnlySet<int>? fullAccessRows = null);

    /// <summary>
    /// Generates a read-only plan proposal without modifying the queue.
    /// </summary>
    /// <param name="project">
    /// Registered project.
    /// </param>
    /// <param name="goal">
    /// Requirements to decompose.
    /// </param>
    /// <param name="token">
    /// Cancels generation.
    /// </param>
    Task<IReadOnlyList<ProposedTask>> PlanAsync(ProjectId project, string goal, CancellationToken token);
}
