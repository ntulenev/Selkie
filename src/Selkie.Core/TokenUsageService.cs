using Selkie.Models.Board;

namespace Selkie.Core;

/// <summary>
/// Aggregates provider deltas by local day. The board serializes updates and report reads.
/// </summary>
internal sealed class TokenUsageService
{
    internal string Report()
    {
        var now = DateTime.Today;
        var recent = _daily.Where(p => p.Key.Date >= now.AddDays(-Lookback)).ToList();
        var lines = recent.GroupBy(p => p.Key.Label).OrderByDescending(g => g.Sum(p => p.Value))
            .Select(g => $"{g.Sum(p => p.Value),12:N0}   {g.Key}");
        return $"Today {Today():N0}   ·   Last seven days {recent.Sum(p => p.Value):N0}\n" +
            string.Join("\n", lines);
    }

    internal void Account(Entry entry, WorkItem? item, string? project)
    {
        if (entry.Context is not { Delta: > 0 } usage) return;
        var date = DateTime.SpecifyKind(entry.At, DateTimeKind.Utc).ToLocalTime().Date;
        var label = item == null ? "Deleted tasks" : $"{project} · {usage.Model ?? item.Model} · " +
            $"{usage.Role ?? "Developer"} · {item.Title}";
        var key = (date, label);
        _daily[key] = checked(_daily.GetValueOrDefault(key) + usage.Delta);
    }

    internal long Today() => _daily.Where(p => p.Key.Date == DateTime.Today).Sum(p => p.Value);

    internal const int Lookback = 6;
    private readonly Dictionary<(DateTime Date, string Label), long> _daily = [];
}
