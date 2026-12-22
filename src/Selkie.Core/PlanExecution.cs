using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Owns the current plan's scope, retry eligibility, worker membership and budget under the board lock.
/// </summary>
internal sealed class PlanExecution
{
    internal static Project Approve(Project project, PlanRun run, IReadOnlyDictionary<WorkItemId, WorkItem> items)
    {
        var selection = run.Cards.ToHashSet();
        foreach (var key in selection)
        {
            if (!items.TryGetValue(key, out var item) || item.ProjectId != project.Id ||
                item.Dependencies.Any(d => !selection.Contains(d) && items[d].Stage != Stage.Done))
                throw new InvalidOperationException("Include every unfinished prerequisite from this project.");
        }
        if (selection.All(key => items[key].Stage == Stage.Done))
            throw new InvalidOperationException("All selected tasks are already complete.");
        var policy = project.Policy;
        var prior = policy.LastPlan;
        var resume = run.Started != default;
        if (resume && (prior == null || prior != run || prior.Tokens > 0 && prior.Used >= prior.Tokens))
            throw new InvalidOperationException("The saved run changed or exhausted its budget. Review the selection.");
        if (!resume && prior != null)
            policy = policy with { PreviousRuns = [.. policy.PreviousRuns.TakeLast(ExecutionPolicy.RunLimit - 1),
                $"{prior.Started:u}  {prior.Mode} · {prior.Cards.Length} cards · {prior.Used:N0} tokens"] };
        var approved = resume ? prior!.Note("Resumed") :
            new PlanRun { Cards = run.Cards, Mode = run.Mode, Tokens = run.Tokens,
                Started = DateTimeOffset.UtcNow }.Note("Started");
        return project with { QueuePaused = false, Policy = policy with { LastPlan = approved } };
    }

    internal void Begin(Project project, bool resume, IReadOnlyDictionary<WorkItemId, WorkItem> items)
    {
        var approved = project.Policy.LastPlan!;
        Project = project.Id;
        Selection = approved.Cards.ToHashSet();
        _recover.Clear();
        if (resume) _recover.UnionWith(Selection.Where(k => items[k].CanRecover));
        Interlocked.Exchange(ref _tokens, approved.Used);
        _current = approved;
    }

    internal void End()
    {
        _current = null;
        Selection = new HashSet<WorkItemId>();
        _recover.Clear();
    }

    internal WorkItem? NextRetry(IEnumerable<WorkItem?> tasks, Func<WorkItem, bool> ready)
    {
        var retry = tasks.FirstOrDefault(t => t != null && _recover.Contains(t.Id) && t.CanRecover && ready(t));
        if (retry != null) _recover.Remove(retry.Id);
        return retry;
    }

    internal void Record(PlanRun run) => _current = run;

    internal long AddUsage(long delta) => _tokens = checked(_tokens + delta);

    internal void Attach(WorkItemId id) => _workers.Add(id);
    internal void Detach(WorkItemId id) => _workers.Remove(id);
    internal bool Owns(WorkItemId id) => _workers.Contains(id);
    internal IReadOnlySet<WorkItemId> Workers => _workers;
    internal IReadOnlySet<WorkItemId> Recovering => _recover;
    internal IReadOnlySet<WorkItemId> Selection { get; private set; } = new HashSet<WorkItemId>();
    internal ProjectId Project { get; private set; } = null!;
    internal PlanRun? Current => _current;
    internal long Tokens => Interlocked.Read(ref _tokens);

    private volatile PlanRun? _current;
    private readonly HashSet<WorkItemId> _workers = [];
    private readonly HashSet<WorkItemId> _recover = [];
    private long _tokens;
}
