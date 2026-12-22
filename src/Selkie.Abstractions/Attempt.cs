using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Abstractions;

/// <summary>
/// One attempt connected to a live board task.
/// </summary>
/// <param name="Project">
/// Repository and default instructions.
/// </param>
/// <param name="Item">
/// Task including any saved thread.
/// </param>
/// <param name="Thread">
/// Persists a newly opened session before starting work.
/// </param>
/// <param name="Log">
/// Appends an event to the transcript.
/// </param>
/// <param name="Ask">
/// Suspends execution until the user responds or cancels.
/// </param>
public sealed record Attempt(Project Project, WorkItem Item, Action<string> Thread,
    Action<string, string> Log, Func<Block, string, Task<HumanReply>> Ask)
{
    /// <summary>
    /// Creates a separate restricted session with no automatic approvals or persistent thread.
    /// </summary>
    /// <param name="project">
    /// Repository and model choices.
    /// </param>
    /// <param name="prompt">
    /// Read-only analysis instructions.
    /// </param>
    public static Attempt Analysis(Project project, string prompt) =>
        new(project, new WorkItem(project.Id, prompt), _ => { }, (_, _) => { },
            (_, _) => throw new InvalidOperationException("Interactive requests are unavailable during analysis."))
            { AnalysisOnly = true };

    public Action<string, string, EventContext>? Progress { get; init; }

    public Action<IReadOnlyList<RateWindow>>? Limits { get; init; }

    /// <summary>
    /// Stable project guidance used for workflow recovery, excluding hints derived from the checkout.
    /// </summary>
    public string? CheckpointInstructions { get; init; }
    public bool AnalysisOnly { get; private init; }
    public AgentProfile? Profile { get; init; }
    public string StagePrompt { get; init; } = "";
    public string? StageThread { get; init; }
    public bool RequireVerdict { get; init; }
    public bool ReadOnly => AnalysisOnly || Project.Policy.Access == ProfileAccess.ReadOnly ||
        Profile?.Access == ProfileAccess.ReadOnly;
    public bool FullAccess => !ReadOnly && Item.FullAccess &&
        Project.Policy.FullAccessRestriction(null) == null &&
        (Profile == null || Profile.Access == ProfileAccess.Task);
    public bool Workspace => !ReadOnly && !FullAccess &&
        (Profile != null || Project.Policy.Access == ProfileAccess.Workspace || Project.Policy.RequireSandbox ||
            Project.Policy.Corrections > 0);
    public string? Conversation => Profile == null ? StageThread ?? Item.ThreadId : StageThread;
}
