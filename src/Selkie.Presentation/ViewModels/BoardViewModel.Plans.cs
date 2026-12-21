using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Coordinates approval, monitoring and local run reports.
/// </summary>
public sealed partial class BoardViewModel
{
    /// <summary>
    /// Saves proposed cards with automatic scheduling disabled before choosing a plan mode.
    /// </summary>
    public async Task<WorkItemId[]> StagePlanAsync()
    {
        if (_board.Running) throw new InvalidOperationException("Pause the global scheduler before staging a run.");
        var tasks = BuildProposal();
        await WriteAsync(() => _board.EnqueuePlan(tasks, true));
        Planning = false;
        Refresh();
        return tasks.Select(t => t.Id).ToArray();
    }

    private WorkItem[] BuildProposal()
    {
        if (Project == null || GenerateCommand.IsRunning || Proposal.Length == 0)
            throw new ArgumentException("Generate a proposal first.");
        var tasks = new List<WorkItem>();
        foreach (var row in Proposal) tasks.Add(row.Build(Project.Id, tasks).WithWorkflow(Project.Policy.DefaultWorkflow));
        return tasks.ToArray();
    }

    /// <summary>
    /// Starts selected tasks with the normal project verification settings.
    /// </summary>
    /// <param name="run">
    /// Approved scope and cadence.
    /// </param>
    public async Task StartBatchAsync(PlanRun run)
    {
        var id = Project!.Id;
        await WriteAsync(() => _board.RunPlan(id, run));
        Refresh();
    }

    /// <summary>
    /// Prevents further dispatch and optionally interrupts active workers.
    /// </summary>
    /// <param name="stop">
    /// Cancel active members too.
    /// </param>
    public async Task HaltBatchAsync(bool stop)
    {
        await WriteAsync(() => _board.PausePlan(stop));
        Refresh();
    }

    /// <summary>
    /// Builds a local Markdown report from task results and verification events.
    /// </summary>
    /// <param name="items">
    /// Selected task snapshots.
    /// </param>
    public Task<string> PlanReportAsync(WorkItem[] items) => _worker.RunAsync(() =>
    {
        var report = new System.Text.StringBuilder("# Implementation report\n");
        foreach (var task in items)
        {
            report.AppendLine($"\n## {task.Title} · {task.Stage}").AppendLine(task.Result ?? task.Reason);
            foreach (var entry in _board.Page(task.Id, null, false).Rows.Where(x => x.Attempt == task.Attempt &&
                x.Source is "Tests" or "Delivery").TakeLast(ReportLines))
                report.AppendLine($"- {entry.Text}");
        }
        return report.ToString();
    });

    public PlanRun? MonitoredPlan => Project?.Policy.LastPlan?.Started == _board.ActivePlan?.Started ? _board.ActivePlan : null;
    public long ReportedTokens => _board.PlanTokens;
    private const int ReportLines = 12;
}
