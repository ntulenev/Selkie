using System.Collections.Immutable;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Models.Board;

/// <summary>
/// Immutable task whose transitions protect ownership, prompt state and review history.
/// </summary>
public sealed record WorkItem
{
    /// <summary>
    /// Creates a new task for a single repository.
    /// </summary>
    /// <param name="projectId">
    /// Owning project.
    /// </param>
    /// <param name="title">
    /// Short task description.
    /// </param>
    public WorkItem(ProjectId projectId, string title)
    {
        ArgumentNullException.ThrowIfNull(projectId);
        ProjectId = projectId;
        Title = CleanTitle(title);
    }

    /// <summary>
    /// Groups a queued card by release, epic, feature and story.
    /// </summary>
    /// <param name="route">
    /// Ordered planning labels separated by slashes.
    /// </param>
    public WorkItem Plan(string route)
    {
        Require(Stage.Todo);
        var parts = route.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > PLAN_LEVELS || parts.Any(p => p.Length > LABEL_SIZE || p.Any(char.IsControl)))
            throw new ArgumentException("Use up to four planning levels of at most 80 characters each.");
        return this with { Roadmap = string.Join(" / ", parts) };
    }

    /// <summary>
    /// Changes editable values without replacing identity, session or history.
    /// </summary>
    /// <param name="title">
    /// Task title.
    /// </param>
    /// <param name="description">
    /// Goal and acceptance criteria.
    /// </param>
    /// <param name="priority">
    /// Scheduling priority.
    /// </param>
    /// <param name="model">
    /// Optional model override.
    /// </param>
    /// <param name="effort">
    /// Optional provider effort setting.
    /// </param>
    /// <param name="instructions">
    /// Extra instructions for this task.
    /// </param>
    public WorkItem Edit(string title, string description, Priority priority, string model = "",
        string effort = "", string instructions = "")
    {
        RequireRunnable();
        if (!Enum.IsDefined(priority)) throw new ArgumentOutOfRangeException(nameof(priority));
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(effort);
        ArgumentNullException.ThrowIfNull(instructions);
        return this with
        {
            Title = CleanTitle(title), Description = description, Priority = priority,
            Model = model.Trim(), Effort = effort.Trim(), Instructions = instructions
        };
    }

    /// <summary>
    /// Changes permissions for an idle task. Leave the privileged thread behind when returning to defaults.
    /// </summary>
    /// <param name="enabled">
    /// Explicit grant for this task and subsequent retries.
    /// </param>
    public WorkItem WithFullAccess(bool enabled)
    {
        RequireRunnable();
        return this with { FullAccess = enabled, ThreadId = FullAccess && !enabled ? null : ThreadId };
    }

    /// <summary>
    /// Pins the selected roles and clears the previous conversation when the workflow changes.
    /// </summary>
    /// <param name="workflow">
    /// Validated settings or null for a standard task.
    /// </param>
    public WorkItem WithWorkflow(Workflow? workflow)
    {
        RequireRunnable();
        workflow?.Validate();
        return this with { Workflow = workflow, ThreadId = Workflow == workflow ? ThreadId : null };
    }

    /// <summary>
    /// Assigns the ordering key within a queue.
    /// </summary>
    /// <param name="position">
    /// Positive sequence number.
    /// </param>
    public WorkItem Place(long position)
    {
        Require(Stage.Todo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(position);
        return this with { Position = position };
    }

    /// <summary>
    /// Starts a new attempt, optionally discarding the previous session.
    /// </summary>
    /// <param name="fresh">
    /// Whether to discard a saved thread.
    /// </param>
    /// <param name="isolated">
    /// Whether the first attempt should create a separate Git working tree.
    /// </param>
    /// <param name="pattern">
    /// Branch template used on the first isolated attempt only.
    /// </param>
    public WorkItem Start(bool fresh = false, bool isolated = false, string pattern = BranchTemplate.Default)
    {
        RequireRunnable();
        Workflow?.Validate();
        return this with
        {
            BranchName = Attempt == 0 && isolated ? BranchTemplate.Expand(pattern, Id.Value, Title) : BranchName,
            Isolated = Attempt == 0 ? isolated : Isolated,
            Stage = Stage.InProgress, Attempt = checked(Attempt + 1), StartedAt = DateTime.UtcNow,
            SummaryOverride = SummaryOverride == "" ? "" : null,
            CompletedAt = null, Result = null, Reason = null, Block = Block.None, ThreadId = fresh ? null : ThreadId
        };
    }

    /// <summary>
    /// Associates a live session with this attempt.
    /// </summary>
    /// <param name="thread">
    /// Provider thread identifier.
    /// </param>
    public WorkItem Attach(string thread)
    {
        Require(Stage.InProgress);
        ArgumentException.ThrowIfNullOrWhiteSpace(thread);
        if (ThreadId != null && ThreadId != thread)
            throw new InvalidOperationException("The resumed thread does not match the saved session.");
        return this with { ThreadId = thread };
    }

    /// <summary>
    /// Suspends a running attempt until a person responds.
    /// </summary>
    /// <param name="kind">
    /// Question or approval.
    /// </param>
    /// <param name="message">
    /// Request to display.
    /// </param>
    public WorkItem Wait(Block kind, string message)
    {
        Require(Stage.InProgress);
        if (kind is not (Block.Approval or Block.Question)) throw new ArgumentOutOfRangeException(nameof(kind));
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return this with { Stage = Stage.Blocked, Block = kind, Reason = message };
    }

    /// <summary>
    /// Continues a suspended attempt without starting another one.
    /// </summary>
    public WorkItem Resume()
    {
        if (!AwaitingInput) throw new InvalidOperationException("No outstanding request.");
        return this with { Stage = Stage.InProgress, Reason = null, Block = Block.None };
    }

    /// <summary>
    /// Records an unsuccessful attempt, including an abandoned request.
    /// </summary>
    /// <param name="kind">
    /// Terminal reason category.
    /// </param>
    /// <param name="reason">
    /// Diagnostic for the next operator.
    /// </param>
    public WorkItem Fail(Block kind, string reason)
    {
        if (!AwaitingInput) Require(Stage.InProgress);
        if (kind is not (Block.Failure or Block.Technical or Block.Interrupted))
            throw new ArgumentOutOfRangeException(nameof(kind));
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return this with { Stage = Stage.Blocked, Block = kind, Reason = reason, CompletedAt = DateTime.UtcNow };
    }

    /// <summary>
    /// Submits the result of a running attempt for human review.
    /// </summary>
    /// <param name="result">
    /// Final response.
    /// </param>
    public WorkItem Complete(string result)
    {
        Require(Stage.InProgress);
        ArgumentNullException.ThrowIfNull(result);
        return this with { Stage = Stage.Review, CompletedAt = DateTime.UtcNow, Result = result };
    }

    /// <summary>
    /// Records acceptance of reviewed work.
    /// </summary>
    public WorkItem Accept()
    {
        Require(Stage.Review);
        return this with { Stage = Stage.Done };
    }

    /// <summary>
    /// Returns accepted work to review without starting an agent or altering its conversation.
    /// </summary>
    public WorkItem Reopen()
    {
        Require(Stage.Done);
        return this with { Stage = Stage.Review };
    }

    /// <summary>
    /// Starts a new turn on the reviewed conversation and retains the request for interrupted retries.
    /// </summary>
    /// <param name="message">
    /// Requested changes to the previous result.
    /// </param>
    /// <param name="files">
    /// Images intended only for this follow-up and its retries.
    /// </param>
    public WorkItem RequestChanges(string message, IReadOnlyList<TaskAttachment>? files = null)
    {
        Require(Stage.Review);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (ThreadId == null) throw new InvalidOperationException("This task has no saved Codex thread.");
        var images = files?.ToImmutableArray() ?? [];
        TaskAttachment.ValidateSet(images, imagesOnly: true);
        var next = this with { Stage = Stage.Todo, FollowUp = message.Trim(), FollowUpFiles = images };
        return next.Start();
    }

    /// <summary>
    /// Replaces the task inputs while the task is editable.
    /// </summary>
    /// <param name="files">
    /// Approved local attachments.
    /// </param>
    public WorkItem WithAttachments(IEnumerable<TaskAttachment> files)
    {
        RequireRunnable();
        ArgumentNullException.ThrowIfNull(files);
        var inputs = files.ToImmutableArray();
        TaskAttachment.ValidateSet(inputs);
        return this with { Attachments = inputs };
    }

    /// <summary>
    /// Records the original commit of an isolated working tree once.
    /// </summary>
    /// <param name="revision">
    /// Full Git commit identifier.
    /// </param>
    public WorkItem RecordBase(string revision)
    {
        Require(Stage.InProgress);
        if (!Isolated || BaseRevision != null) throw new InvalidOperationException("Unexpected workspace revision.");
        ArgumentException.ThrowIfNullOrWhiteSpace(revision);
        if (!revision.All(Uri.IsHexDigit)) throw new ArgumentException("Invalid Git revision.");
        return this with { BaseRevision = revision };
    }

    /// <summary>
    /// Assigns distinct prerequisite tasks without changing the execution state.
    /// </summary>
    /// <param name="tasks">
    /// Identifiers required before dispatch.
    /// </param>
    public WorkItem WithDependencies(IEnumerable<WorkItemId> tasks)
    {
        RequireRunnable();
        ArgumentNullException.ThrowIfNull(tasks);
        var ids = tasks.Distinct().ToImmutableArray();
        if (ids.Contains(Id) || ids.Any(id => id == null))
            throw new ArgumentException("Choose another task as the prerequisite.");
        return this with { Dependencies = ids };
    }

    private static string CleanTitle(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        return title.Trim();
    }

    private void RequireRunnable()
    {
        if (!CanRun) throw new InvalidOperationException("Only queued or stopped tasks can be edited or started.");
    }

    /// <summary>
    /// Overrides the local summary of an accepted result without changing the execution record.
    /// </summary>
    /// <param name="summary">
    /// Edited summary, empty to exclude this task or null for automatic extraction.
    /// </param>
    public WorkItem Annotate(string? summary)
    {
        Require(Stage.Done);
        if (summary?.Length > TaskSummary.MAX_LENGTH)
            throw new ArgumentException($"Limit task summaries to {TaskSummary.MAX_LENGTH} characters.");
        return this with { SummaryOverride = summary?.Trim() };
    }

    private void Require(Stage expected)
    {
        if (Stage != expected) throw new InvalidOperationException($"Expected {expected}, found {Stage}.");
    }

    public ImmutableArray<TaskAttachment> FollowUpFiles { get; private init; } = [];
    public ImmutableArray<TaskAttachment> Attachments { get; private init; } = [];
    public ImmutableArray<WorkItemId> Dependencies { get; private init; } = [];
    public bool Isolated { get; private init; }
    public string? BaseRevision { get; private init; }
    public string? BranchName { get; private init; }
    public string Branch => BranchName ?? $"feature/selkie-{Id.Value:N}";
    public Workflow? Workflow { get; private init; }
    public bool FullAccess { get; private init; }
    public bool AwaitingInput => Stage == Stage.Blocked && Block is Block.Approval or Block.Question;
    public bool CanRecover => Block == Block.Interrupted ||
        Block == Block.Technical && Reason != null &&
        _transient.Any(part => Reason.Contains(part, StringComparison.OrdinalIgnoreCase));
    private static readonly string[] _transient =
        ["connection reset", "network is unreachable", "rate limit", "temporarily unavailable", "connection refused",
            "stream disconnected", "idle limit", "timed out"];
    public bool CanRun => Stage == Stage.Todo || Stage == Stage.Blocked && !AwaitingInput;
    public WorkItemId Id { get; private init; } = WorkItemId.New();
    public ProjectId ProjectId { get; private init; }
    public string Title { get; private init; }
    public string Description { get; private init; } = "";
    public Priority Priority { get; private init; } = Priority.Normal;
    public long Position { get; private init; }
    public Stage Stage { get; private init; }
    public string Roadmap { get; private init; } = "";
    public string Model { get; private init; } = "";
    public string Effort { get; private init; } = "";
    public string Instructions { get; private init; } = "";
    public DateTime CreatedAt { get; private init; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; private init; }
    public DateTime? CompletedAt { get; private init; }
    public string? FollowUp { get; private init; }
    public string? ThreadId { get; private init; }
    public string? SummaryOverride { get; private init; }
    public string? Result { get; private init; }
    public Block Block { get; private init; }
    public string? Reason { get; private init; }
    public int Attempt { get; private init; }

    private const int PLAN_LEVELS = 4;
    private const int LABEL_SIZE = 80;
}
