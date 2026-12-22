using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Controls scheduling, machine limits and scoped execution plans.
/// </summary>
public interface IScheduling
{
    /// <summary>
    /// Applies machine limits and the latest local pressure signal.
    /// </summary>
    /// <param name="limits">
    /// Validated scheduling preferences.
    /// </param>
    /// <param name="pressure">
    /// Hold reason, empty to release a hold, or null to retain the last measurement.
    /// </param>
    void Machine(MachineLimits limits, string? pressure);

    /// <summary>
    /// Summarizes reported tokens across local tasks for the last seven days.
    /// </summary>
    string UsageReport();

    /// <summary>
    /// Samples scheduling holds without making the desktop wait for a board write.
    /// </summary>
    /// <param name="id">
    /// Project whose queue is visible.
    /// </param>
    DispatchStatus? ReadDispatchStatus(ProjectId id);

    string DispatchError { get; }
    string HoldReason { get; }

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
    /// <param name="started">
    /// Optional run identity to protect against a change while the monitor is open.
    /// </param>
    /// <returns>
    /// Number of workers sent a cancellation request.
    /// </returns>
    int PausePlan(bool stop, DateTimeOffset? started = null);

    int PlanWorkerCount { get; }

    /// <summary>
    /// Indicates whether the scheduler is idle across all projects and available for a plan.
    /// </summary>
    bool CanStartPlan { get; }

    PlanRun? ActivePlan { get; }
    long PlanTokens { get; }

    /// <summary>
    /// Controls automatic dispatch without interrupting existing work.
    /// </summary>
    /// <param name="enabled">
    /// Whether queued tasks may start automatically.
    /// </param>
    void Schedule(bool enabled);
}
