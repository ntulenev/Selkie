using Selkie.Models.Board;

namespace Selkie.Core;

/// <summary>
/// Applies host-wide limits before reserving any new worker slots.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public void Machine(MachineLimits limits, string pressure)
    {
        limits.Validate();
        lock (_gate)
        {
            _machine = limits;
            _pressure = limits.Pressure ? pressure : "";
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public string UsageReport()
    {
        lock (_gate)
        {
            var now = DateTime.Today;
            var recent = _daily.Where(p => p.Key.Date >= now.AddDays(-Lookback)).ToList();
            var lines = recent.GroupBy(p => p.Key.Label).OrderByDescending(g => g.Sum(p => p.Value))
                .Select(g => $"{g.Sum(p => p.Value),12:N0}   {g.Key}");
            return $"Today {Today():N0}   ·   Last seven days {recent.Sum(p => p.Value):N0}\n" +
                string.Join("\n", lines);
        }
    }

    private void Account(Entry entry)
    {
        if (entry.Context is not { Delta: > 0 } usage) return;
        _items.TryGetValue(entry.WorkItemId, out var item);
        var date = DateTime.SpecifyKind(entry.At, DateTimeKind.Utc).ToLocalTime().Date;
        var label = item == null ? "Deleted tasks" : $"{_projects[item.ProjectId].Name} · {usage.Model ?? item.Model} · " +
            $"{usage.Role ?? "Developer"} · {item.Title}";
        var key = (date, label);
        _daily[key] = checked(_daily.GetValueOrDefault(key) + usage.Delta);
    }

    private long Today() => _daily.Where(p => p.Key.Date == DateTime.Today).Sum(p => p.Value);

    private bool Capacity() => _machine.Workers == 0 || _active.Count < _machine.Workers;

    private string Hold()
    {
        if (!Capacity()) return "Worker limit reached";
        if (!_machine.Permits(DateTime.Now.Hour)) return "Outside scheduled hours";
        if (_machine.DailyTokens > 0 && Today() >= _machine.DailyTokens) return "Daily token limit reached";
        return _pressure;
    }

    public string HoldReason { get { lock (_gate) return Hold(); } }
    private const int Lookback = 6;
    private MachineLimits _machine = new();
    private string _pressure = "";
    private readonly Dictionary<(DateTime Date, string Label), long> _daily = [];
}
