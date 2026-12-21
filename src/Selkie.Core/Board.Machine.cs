using Selkie.Models.Board;

namespace Selkie.Core;

/// <summary>
/// Applies host-wide limits before reserving any new worker slots.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public void Machine(MachineLimits limits, string? pressure)
    {
        limits.Validate();
        lock (_gate)
        {
            _machine = limits;
            if (pressure != null) _pressure = pressure;
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public string UsageReport()
    {
        lock (_gate) return _usage.Report();
    }

    private void Account(Entry entry)
    {
        _items.TryGetValue(entry.WorkItemId, out var item);
        _usage.Account(entry, item, item == null ? null : _projects[item.ProjectId].Name);
    }

    private bool Capacity() => _machine.Workers == 0 || _active.Count < _machine.Workers;

    private string Hold()
    {
        if (!Capacity()) return "Worker limit reached";
        if (!_machine.Permits(DateTime.Now.Hour)) return "Outside scheduled hours";
        if (_machine.DailyTokens > 0 && _usage.Today() >= _machine.DailyTokens) return "Daily token limit reached";
        return _machine.Pressure ? _pressure : "";
    }

    public string HoldReason { get { lock (_gate) return Hold(); } }
    private readonly TokenUsageService _usage = new();
    private MachineLimits _machine = new();
    private string _pressure = "";
}
