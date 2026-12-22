using Microsoft.Extensions.Logging;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Starts eligible workers after mutations have committed. All entry points, including
/// timer callbacks, pause on automatic launch failure without invalidating the caller's write.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public WorkItem StartSession(ProjectId id, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        const int titleLimit = 90;
        var line = text.Trim().Split('\n')[0].Trim();
        var title = line[..Math.Min(titleLimit, line.Length)];
        lock (_gate)
        {
            var project = _projects[id];
            var card = new WorkItem(id, title).Edit(title, text, Priority.Normal)
                .WithWorkflow(project.Policy.DefaultWorkflow);
            if (_closing || Busy(card))
                throw new InvalidOperationException("No session started. Wait for a free worker and try again.");
            var last = _items.Values.Select(t => t.Position).DefaultIfEmpty().Max();
            // The first durable write includes the running state. Admission is checked under the same gate.
            Launch(card.Place(checked(last + 1)));
            return _items[card.Id];
        }
    }

    private bool Busy(WorkItem candidate)
    {
        var project = _projects[candidate.ProjectId];
        if (!Capacity() || _gitBusy.Contains(project.Id)) return true;
        var active = _active.Keys.Select(id => _items[id]).Where(t => t.ProjectId == project.Id).ToArray();
        return !QueuePolicy.CanShare(project, candidate, active);
    }

    private void ScheduleReset()
    {
        _reset?.Dispose();
        var now = DateTimeOffset.UtcNow;
        var until = _limits.Where(w => w.UsedPercent >= EXHAUSTED && w.Resets > now)
            .Select(w => w.Resets).Max();
        if (until == null || _closing) return;
        var delay = until.Value - now;
        _reset = new Timer(_ =>
        {
            lock (_gate)
            {
                if (_closing) return;
                ScheduleReset();
                Dispatch();
            }
        }, null, delay > _day ? _day : delay, Timeout.InfiniteTimeSpan);
    }

    private void Dispatch()
    {
        try { DispatchReady(); }
        catch (Exception error)
        {
            _running = false;
            DispatchError = "Automatic start failed. Check storage before restarting the scheduler.";
            _logger.LogError(error, "Automatic dispatch failed. Scheduling paused.");
            Interlocked.Increment(ref _revision);
        }
    }

    /// <inheritdoc/>
    public DispatchStatus? ReadDispatchStatus(ProjectId id)
    {
        if (!_gate.TryEnter()) return null;
        try
        {
            if (!_running) return new DispatchStatus
            {
                Hold = DispatchError.Length > 0 ? DispatchError :
                    _planExecution.Current is { Tokens: > 0 } plan && plan.Used >= plan.Tokens
                        ? "Plan token limit reached" : _planExecution.Current != null ? "Plan paused" : "Scheduler paused"
            };
            var hold = Hold();
            if (hold.Length == 0 && RateLimited()) hold = "Codex limit reached";
            if (hold.Length == 0 && _gitBusy.Contains(id)) hold = "Git operation in progress";
            return new DispatchStatus
            {
                Hold = hold, Plan = _planExecution.Current,
                ProjectBusy = _projects.TryGetValue(id, out var project) &&
                    _active.Keys.Count(key => _items[key].ProjectId == id) >= project.MaxConcurrency
            };
        }
        finally { _gate.Exit(); }
    }

    private bool RateLimited() =>
        _limits.Any(w => w.UsedPercent >= EXHAUSTED && w.Resets > DateTimeOffset.UtcNow);

    private bool AdmissionBlocked() => Hold().Length != 0 || RateLimited();

    private void DispatchReady()
    {
        using var batch = GroupChanges();
        if (!_running || _closing) return;
        if (_planExecution.Current is { } plan)
        {
            DispatchPlan(plan);
            return;
        }
        if (AdmissionBlocked()) return;
        foreach (var project in _projects.Values)
        {
            if (_gitBusy.Contains(project.Id)) continue;
            foreach (var next in QueuePolicy.Select(project, _items, _active.Keys))
            {
                if (!Capacity()) return;
                Launch(next);
            }
        }
    }

    private void Launch(WorkItem item, bool fresh = false)
    {
        var project = _projects[item.ProjectId];
        BeginAttempt(item.Start(fresh, project.UseWorktrees, project.BranchPattern), "Started", "Board",
            !fresh && item.Stage == Stage.Blocked);
    }

    private void BeginAttempt(WorkItem started, string message, string source, bool resume = false)
    {
        var project = _projects[started.ProjectId];
        if (_running && _planExecution.Current != null && !_planExecution.Selection.Contains(started.Id))
            throw new InvalidOperationException("Pause the running plan to launch unrelated tasks.");
        var dependencies = Dependencies(started);
        Commit(started, message, source);
        var session = new Session { Resume = resume };
        var scope = _running && _planExecution.Selection.Contains(started.Id) ? _planExecution.Current : null;
        _active.Add(started.Id, session);
        if (scope != null) _planExecution.Attach(started.Id);
        session.Worker = Task.Run(() => ExecuteAsync(project, started, session, dependencies, scope));
    }
}
