using Selkie.Models.Board;

namespace Selkie.Core;

/// <summary>
/// Aggregates provider deltas by local day. The board serializes updates and report reads.
/// </summary>
internal sealed class TokenUsageService
{
    internal string Report()
    {
        Trim();
        var recent = _daily.Where(p => p.Key.Date <= _today).ToList();
        var lines = recent.GroupBy(p => p.Key.Label).OrderByDescending(g => g.Sum(p => p.Value))
            .Select(g => $"{g.Sum(p => p.Value),12:N0}   {g.Key}");
        return $"Today {Today():N0}   ·   Last seven days {recent.Sum(p => p.Value):N0}\n" +
            string.Join("\n", lines);
    }

    internal void Account(Entry entry, WorkItem? item, string? project)
    {
        if (entry.Context is not { Delta: > 0 } usage) return;
        var date = DateTime.SpecifyKind(entry.At, DateTimeKind.Utc).ToLocalTime().Date;
        Trim();
        if (date < _today.AddDays(-Lookback)) return;
        var label = item == null ? "Deleted tasks" : $"{project} · {usage.Model ?? item.Model} · " +
            $"{usage.Role ?? "Developer"} · {item.Title}";
        var key = (date, label);
        _daily[key] = checked(_daily.GetValueOrDefault(key) + usage.Delta);
    }

    internal long Today()
    {
        Trim();
        return _daily.Where(p => p.Key.Date == _today).Sum(p => p.Value);
    }

    private void Trim()
    {
        var today = DateTime.Today;
        if (_today == today) return;
        _today = today;
        var oldest = today.AddDays(-Lookback);
        foreach (var key in _daily.Keys.Where(key => key.Date < oldest).ToArray()) _daily.Remove(key);
    }

    internal const int Lookback = 6;
    private DateTime _today;
    private readonly Dictionary<(DateTime Date, string Label), long> _daily = [];
}
