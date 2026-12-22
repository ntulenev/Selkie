using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Updates tasks and controls individual execution sessions.
/// </summary>
public interface ITaskCommands
{
    /// <summary>
    /// Starts a new Studio session without leaving a queued task if admission fails.
    /// </summary>
    /// <param name="id">
    /// Project whose current defaults apply.
    /// </param>
    /// <param name="text">
    /// Coding request to run.
    /// </param>
    WorkItem StartSession(ProjectId id, string text);

    /// <summary>
    /// Updates queued cards atomically before considering dispatch.
    /// </summary>
    /// <param name="items">
    /// Current snapshots of selected tasks.
    /// </param>
    /// <param name="route">
    /// Milestone and story path.
    /// </param>
    /// <param name="priority">
    /// Scheduling priority.
    /// </param>
    void PlanTasks(IReadOnlyList<WorkItem> items, string route, Priority priority);

    /// <summary>
    /// Adds a new, unplaced task to the queue.
    /// </summary>
    /// <param name="draft">
    /// Task identity and editable values.
    /// </param>
    void Save(WorkItem draft);

    /// <summary>
    /// Updates an inactive task only if its original snapshot is still current.
    /// </summary>
    /// <param name="original">
    /// Snapshot from the start of editing.
    /// </param>
    /// <param name="draft">
    /// New values for the same task.
    /// </param>
    void EditTask(WorkItem original, WorkItem draft);

    /// <summary>
    /// Updates the access grant alone after checking the current task and project limits.
    /// </summary>
    /// <param name="expected">
    /// Snapshot displayed when the user confirmed the change.
    /// </param>
    /// <param name="enabled">
    /// Whether eligible roles may request full access on subsequent attempts.
    /// </param>
    void SetFullAccess(WorkItem expected, bool enabled);

    /// <summary>
    /// Validates an entire proposed graph and enqueues it in one database transaction.
    /// </summary>
    /// <param name="drafts">
    /// New tasks in the proposed queue order.
    /// </param>
    /// <param name="requireIdle">
    /// Reject staging for scoped approval if global scheduling has resumed.
    /// </param>
    void EnqueuePlan(IReadOnlyList<WorkItem> drafts, bool requireIdle = false);

    /// <summary>
    /// Swaps adjacent tasks of equal priority.
    /// </summary>
    /// <param name="id">
    /// Queued task.
    /// </param>
    /// <param name="up">
    /// Move toward the front of the queue.
    /// </param>
    void Move(WorkItemId id, bool up);

    /// <summary>
    /// Reorders a queued card within its priority band.
    /// </summary>
    /// <param name="id">
    /// Dragged card.
    /// </param>
    /// <param name="target">
    /// Destination card.
    /// </param>
    void MoveTo(WorkItemId id, WorkItemId target);

    /// <summary>
    /// Deletes an inactive task and its transcript.
    /// </summary>
    /// <param name="id">
    /// Task to remove.
    /// </param>
    void Delete(WorkItemId id);

    /// <summary>
    /// Records the user's acceptance of successful work.
    /// </summary>
    /// <param name="id">
    /// Task awaiting review.
    /// </param>
    void Accept(WorkItemId id);

    /// <summary>
    /// Returns an accepted task to review for further work.
    /// </summary>
    /// <param name="id">
    /// Accepted task.
    /// </param>
    void Reopen(WorkItemId id);

    /// <summary>
    /// Sends feedback when the project is idle. Revoked threads are replaced on the next turn.
    /// </summary>
    /// <param name="review">
    /// Snapshot containing the result seen by the reviewer.
    /// </param>
    /// <param name="message">
    /// New instructions for this turn.
    /// </param>
    /// <param name="files">
    /// Screenshots for the new request.
    /// </param>
    void RequestChanges(WorkItem review, string message, IReadOnlyList<TaskAttachment>? files = null);

    /// <summary>
    /// Starts a specific queued task or retries a stopped attempt.
    /// </summary>
    /// <param name="id">
    /// Task to run immediately.
    /// </param>
    /// <param name="fresh">
    /// Discard a broken thread reference and start a new session.
    /// </param>
    void Start(WorkItemId id, bool fresh = false);

    /// <summary>
    /// Cancels a running or waiting attempt.
    /// </summary>
    /// <param name="id">
    /// Active task.
    /// </param>
    void Stop(WorkItemId id);

    /// <summary>
    /// Responds to the displayed prompt only, including explicit one-time approval decisions.
    /// </summary>
    /// <param name="prompt">
    /// Snapshot that the user reviewed.
    /// </param>
    /// <param name="answer">
    /// Question answer or approval decision.
    /// </param>
    void Respond(WorkItem prompt, HumanReply answer);
}
