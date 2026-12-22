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
            var project = PlanExecution.Approve(_projects[id], run, _items);
            SaveProject(project);
            _planExecution.Begin(project, run.Started != default, _items);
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
            if (started != null && _planExecution.Current?.Started != started)
                throw new InvalidOperationException("The monitored run changed. Refresh the monitor.");
            if (_planExecution.Current == null) return 0;
            _running = false;
            var count = stop ? CancelPlanWorkers(budgetReached: false) : 0;
            Interlocked.Increment(ref _revision);
            UpdateRun(_planExecution.Current.Note(count > 0 ? "Stop requested" : "Paused"));
            return count;
        }
    }

    private void RequireMutableSelection(WorkItemId key)
    {
        if (_running && _planExecution.Selection.Contains(key))
            throw new InvalidOperationException("Pause the approved plan before editing or removing its tasks.");
    }

    private void DispatchPlan(PlanRun run)
    {
        var items = run.Cards.Select(key => _items.GetValueOrDefault(key)).ToArray();
        if (items.Any(t => t == null) || items.All(t => t!.Stage == Stage.Done))
        {
            _running = false;
            if (items.All(t => t?.Stage == Stage.Done)) UpdateRun(run.Note("Completed"));
            _planExecution.End();
            return;
        }
        // Holds restrict new workers, never the completion of previously accepted work.
        if (AdmissionBlocked()) return;
        var project = _projects[items[0]!.ProjectId];
        if (_gitBusy.Contains(project.Id)) return;
        if (_planExecution.Recovering.Count != 0 && _active.Count == 0 &&
            QueuePolicy.Evaluate(project, _items.Values, _active.Count, run.Mode,
                _planExecution.Selection, _planExecution.Recovering) == QueueHold.None &&
            _planExecution.NextRetry(items, Ready) is { } retry)
        {
            Launch(retry);
            return;
        }
        if (QueuePolicy.Evaluate(project, _items.Values, _active.Count, run.Mode,
            _planExecution.Selection) != QueueHold.None) return;
        var ready = QueuePolicy.Select(project, _items, _active.Keys, _planExecution.Selection);
        foreach (var item in ready)
        {
            if (!Capacity()) break;
            Launch(item);
            if (run.Mode != PlanMode.Autonomous) break;
        }
    }

    private void CountPlanUsage(WorkItemId id, long delta, Entry entry)
    {
        if (_planExecution.Current is not { } plan || !_planExecution.Owns(id)) return;
        var used = _planExecution.AddUsage(delta);
        var exceeded = plan.Tokens != 0 && used >= plan.Tokens;
        var updated = plan with { Used = used };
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
        foreach (var key in _planExecution.Workers.ToArray())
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
        var key = _planExecution.Project;
        var project = _projects[key];
        var updated = project with { Policy = project.Policy with { LastPlan = run } };
        if (entry == null) _store.Save(updated);
        else _store.SaveUsage(updated, entry);
        _projects[key] = updated;
        _planExecution.Record(run);
        Publish();
    }

    private static Project WithHistory(Project project, Project current) => project with
    {
        Policy = project.Policy with
        {
            LastPlan = current.Policy.LastPlan, PreviousRuns = current.Policy.PreviousRuns
        }
    };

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
            try { return _planExecution.Workers.Count; }
            finally { _gate.Exit(); }
        }
    }

    public PlanRun? ActivePlan => _planExecution.Current;
    public long PlanTokens => _planExecution.Tokens;
    private readonly PlanExecution _planExecution = new();
}
