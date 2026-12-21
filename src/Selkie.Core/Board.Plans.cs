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
            if (_closing || _running || _active.Count != 0 || _gitBusy.Count != 0)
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
            var approved = run with { Started = DateTimeOffset.UtcNow };
            SaveProject(project with { QueuePaused = false, Policy = project.Policy with { LastPlan = approved } });
            _selection = selection;
            Interlocked.Exchange(ref _planTokens, 0);
            _plan = approved;
            _running = true;
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public void PausePlan(bool stop)
    {
        lock (_gate)
        {
            if (_plan == null) return;
            _running = false;
            if (stop)
                foreach (var key in _planWorkers.ToArray())
                    if (_active.TryGetValue(key, out var worker)) worker.Cancel();
            Interlocked.Increment(ref _revision);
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
            return;
        }
        var project = _projects[items[0]!.ProjectId];
        if (_gitBusy.Contains(project.Id) || project.QueuePaused) return;
        if (run.Mode != PlanMode.Autonomous && (items.Any(t => t!.Stage is Stage.Blocked or Stage.Review)
            || _active.Count != 0)) return;
        var ready = QueuePolicy.Select(project, _items, _active.Keys, _selection);
        foreach (var item in ready)
        {
            Launch(item);
            if (run.Mode != PlanMode.Autonomous) break;
        }
    }

    private void CountPlanUsage(WorkItemId id, long delta)
    {
        if (_plan is not { } plan || !_planWorkers.Contains(id)) return;
        _planTokens = checked(_planTokens + delta);
        if (plan.Tokens == 0 || _planTokens < plan.Tokens) return;
        foreach (var pair in _active.Where(x => _planWorkers.Contains(x.Key)).ToArray())
        {
            pair.Value.BudgetReached = true;
            pair.Value.Cancel();
        }
        _running = false;
    }

    public PlanRun? ActivePlan => _plan;
    public long PlanTokens => Interlocked.Read(ref _planTokens);
    private volatile PlanRun? _plan;
    private HashSet<WorkItemId> _selection = [];
    private readonly HashSet<WorkItemId> _planWorkers = [];
    private long _planTokens;
}
