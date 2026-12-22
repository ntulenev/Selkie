using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Scopes automatic scheduling to one approved batch across the entire board.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public void RunPlan(ProjectId id, PlanRun run)
    {
        run.Validate();
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (!IdleForPlan)
                throw new InvalidOperationException("Pause scheduling and finish active work first.");
            var project = _projects[id];
            var selection = run.Cards.ToHashSet();
            foreach (var key in selection)
            {
                if (!_items.TryGetValue(key, out var item) || item.ProjectId != id ||
                    item.Dependencies.Any(d => !selection.Contains(d) && _items[d].Stage != Stage.Done))
                    throw new InvalidOperationException("Include every unfinished prerequisite from this project.");
            }
            if (selection.All(key => _items[key].Stage == Stage.Done))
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
            SaveProject(project with { QueuePaused = false, Policy = policy with { LastPlan = approved } });
            _recover.Clear();
            if (resume)
                _recover.UnionWith(selection.Where(k => _items[k].CanRecover));
            _runProject = id;
            _selection = selection;
            Interlocked.Exchange(ref _planTokens, approved.Used);
            _plan = approved;
            DispatchError = "";
            _running = true;
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public int PausePlan(bool stop, DateTimeOffset? started = null)
    {
        lock (_gate)
        {
            if (started != null && _plan?.Started != started)
                throw new InvalidOperationException("The monitored run changed. Refresh the monitor.");
            if (_plan == null) return 0;
            _running = false;
            var count = stop ? CancelPlanWorkers(budgetReached: false) : 0;
            Interlocked.Increment(ref _revision);
            UpdateRun(_plan.Note(count > 0 ? "Stop requested" : "Paused"));
            return count;
        }
    }

    private void RequireMutableSelection(WorkItemId key)
    {
        if (_running && _selection.Contains(key))
            throw new InvalidOperationException("Pause the approved plan before editing or removing its tasks.");
    }

    private void DispatchPlan(PlanRun run)
    {
        var items = run.Cards.Select(key => _items.GetValueOrDefault(key)).ToArray();
        if (items.Any(t => t == null) || items.All(t => t!.Stage == Stage.Done))
        {
            _running = false;
            if (items.All(t => t?.Stage == Stage.Done)) UpdateRun(run.Note("Completed"));
            _plan = null;
            _selection.Clear();
            _recover.Clear();
            return;
        }
        var project = _projects[items[0]!.ProjectId];
        if (_gitBusy.Contains(project.Id) || project.QueuePaused) return;
        if (!PlanAdmission.CanDispatch(project, run.Mode, _items.Values, _selection, _recover, _active.Count)) return;
        if (_recover.Count != 0 && _active.Count == 0)
        {
            var retry = items.FirstOrDefault(t => t != null && _recover.Contains(t.Id) &&
                t.CanRecover && Ready(t));
            if (retry != null)
            {
                _recover.Remove(retry.Id);
                Launch(retry);
                return;
            }
        }
        if (run.Mode != PlanMode.Autonomous && (items.Any(t => t!.Stage is Stage.Blocked or Stage.Review)
            || _active.Count != 0)) return;
        var ready = QueuePolicy.Select(project, _items, _active.Keys, _selection);
        foreach (var item in ready)
        {
            if (!Capacity()) break;
            Launch(item);
            if (run.Mode != PlanMode.Autonomous) break;
        }
    }

    private void CountPlanUsage(WorkItemId id, long delta, Entry entry)
    {
        if (_plan is not { } plan || !_planWorkers.Contains(id)) return;
        _planTokens = checked(_planTokens + delta);
        var exceeded = plan.Tokens != 0 && _planTokens >= plan.Tokens;
        var updated = plan with { Used = _planTokens };
        try { UpdateRun(exceeded ? updated.Note("Budget exhausted") : updated, entry); }
        catch
        {
            _running = false;
            CancelPlanWorkers(budgetReached: exceeded);
            throw;
        }
        if (!exceeded) return;
        _running = false;
        CancelPlanWorkers(budgetReached: true);
    }

    private int CancelPlanWorkers(bool budgetReached)
    {
        var count = 0;
        foreach (var key in _planWorkers.ToArray())
        {
            if (!_active.TryGetValue(key, out var worker)) continue;
            if (budgetReached) worker.BudgetReached = true;
            if (worker.Token.IsCancellationRequested) continue;
            worker.Cancel();
            count++;
        }
        return count;
    }

    private void UpdateRun(PlanRun run, Entry? entry = null)
    {
        var key = _runProject!;
        var project = _projects[key];
        var updated = project with { Policy = project.Policy with { LastPlan = run } };
        if (entry == null) _store.Save(updated);
        else _store.SaveUsage(updated, entry);
        _projects[key] = updated;
        _plan = run;
        Publish();
    }

    private static Project WithHistory(Project project, Project current) => project with
    {
        Policy = project.Policy with
        {
            LastPlan = current.Policy.LastPlan, PreviousRuns = current.Policy.PreviousRuns
        }
    };

    private ProjectId? _runProject;
    private readonly HashSet<WorkItemId> _recover = [];
    /// <inheritdoc/>
    public bool CanStartPlan
    {
        get
        {
            if (!_gate.TryEnter()) return false;
            try { return IdleForPlan; }
            finally { _gate.Exit(); }
        }
    }

    private bool IdleForPlan => !_closing && !_running && _active.Count == 0 && _gitBusy.Count == 0;
    public int PlanWorkerCount
    {
        get
        {
            if (!_gate.TryEnter()) return 0;
            try { return _planWorkers.Count; }
            finally { _gate.Exit(); }
        }
    }

    public PlanRun? ActivePlan => _plan;
    public long PlanTokens => Interlocked.Read(ref _planTokens);
    private volatile PlanRun? _plan;
    private HashSet<WorkItemId> _selection = [];
    private readonly HashSet<WorkItemId> _planWorkers = [];
    private long _planTokens;
}
