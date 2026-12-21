using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Application operations available to desktop clients without storage or agent access.
/// </summary>
public interface IBoard
{
    /// <summary>
    /// Applies machine limits and the latest local pressure signal.
    /// </summary>
    /// <param name="limits">
    /// Validated scheduling preferences.
    /// </param>
    /// <param name="pressure">
    /// Human-readable reason to hold automatic work, or empty.
    /// </param>
    void Machine(MachineLimits limits, string pressure);

    /// <summary>
    /// Summarizes reported tokens across local tasks for the last seven days.
    /// </summary>
    string UsageReport();

    string HoldReason { get; }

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
    /// Starts a scoped plan with a fresh allowance of reported tokens.
    /// </summary>
    /// <param name="id">
    /// Owning project.
    /// </param>
    /// <param name="run">
    /// Approved cards and dispatch policy.
    /// </param>
    void RunPlan(ProjectId id, PlanRun run);

    /// <summary>
    /// Pauses automatic starts and optionally cancels active members.
    /// </summary>
    /// <param name="stop">
    /// Whether to cancel work in progress.
    /// </param>
    void PausePlan(bool stop);

    PlanRun? ActivePlan { get; }
    long PlanTokens { get; }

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
    Idea ApproveIdea(Idea idea, bool start);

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

    IReadOnlyList<RateWindow> Limits { get; }
    long StateRevision { get; }

    /// <summary>
    /// Returns every task snapshot without opening execution history.
    /// </summary>
    IReadOnlyList<WorkItem> Snapshot();

    long Revision { get; }
    bool Running { get; }

    /// <summary>
    /// Returns a stable snapshot ordered for the sidebar.
    /// </summary>
    IReadOnlyList<Project> Projects();

    /// <summary>
    /// Returns the current queue followed by other board columns.
    /// </summary>
    /// <param name="project">
    /// Selected project.
    /// </param>
    IReadOnlyList<WorkItem> Tasks(ProjectId project);

    /// <summary>
    /// Loads the selected transcript on demand.
    /// </summary>
    /// <param name="id">
    /// Task identifier.
    /// </param>
    /// <param name="after">
    /// Last event already observed, or zero to read from the beginning.
    /// </param>
    /// <param name="limit">
    /// Maximum number of events to return.
    /// </param>
    IReadOnlyList<Entry> History(WorkItemId id, long after = 0, int limit = int.MaxValue);

    /// <summary>
    /// Reads a bounded history page around an exclusive event cursor.
    /// </summary>
    /// <param name="id">
    /// Selected task.
    /// </param>
    /// <param name="cursor">
    /// Event boundary or null for the tail.
    /// </param>
    /// <param name="forward">
    /// Select rows newer than the cursor.
    /// </param>
    HistoryPage Page(WorkItemId id, long? cursor, bool forward);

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

    /// <summary>
    /// Adds a queued task or edits only the user-owned fields of an inactive task.
    /// </summary>
    /// <param name="draft">
    /// Task identity and editable values.
    /// </param>
    void Save(WorkItem draft);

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
    /// Finds tasks by project, text, status, priority or saved transcript.
    /// </summary>
    /// <param name="text">
    /// User search phrase.
    /// </param>
    IReadOnlyList<WorkItem> Search(string text);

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
    /// Sends feedback to the reviewed thread if the project is idle.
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
    /// Controls automatic dispatch without interrupting existing work.
    /// </summary>
    /// <param name="enabled">
    /// Whether queued tasks may start automatically.
    /// </param>
    void Schedule(bool enabled);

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
