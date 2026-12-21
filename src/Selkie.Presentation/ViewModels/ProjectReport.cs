using System.Text;
using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Builds a per-project report from retained history without loading entire transcripts.
/// </summary>
internal static class ProjectReport
{
    internal static string Create(IReadOnlyList<WorkItem> cards, IBoardQueries board, CancellationToken token)
    {
        var days = new Dictionary<DateOnly, long>();
        var agents = new Dictionary<string, long>();
        var tasks = new StringBuilder();
        var now = DateOnly.FromDateTime(DateTime.Today);
        var recorded = 0;
        var automatic = 0;
        foreach (var card in cards.Where(t => t.Attempt > 0))
        {
            long cursor = 0;
            var counter = new UsageCounter();
            var known = false;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var entries = board.History(card.Id, cursor, HistoryPage.SIZE);
                foreach (var entry in entries)
                {
                    if (Delivered(entry)) automatic++;
                    if (entry.Context is not { Total: not null } context) continue;
                    known = true;
                    var delta = counter.Add(context);
                    var day = DateOnly.FromDateTime(DateTime.SpecifyKind(entry.At, DateTimeKind.Utc).ToLocalTime());
                    var name = $"{context.Role ?? "Unknown"} · {context.Model ?? "Default"}";
                    agents[name] = agents.GetValueOrDefault(name) + delta;
                    days[day] = days.GetValueOrDefault(day) + delta;
                }
                if (entries.Count < HistoryPage.SIZE) break;
                cursor = entries[^1].Id;
            }
            if (known) recorded++;
            var tokens = known ? $"{counter.Total:N0}" + (counter.Partial ? " partial" : "") : "unknown";
            tasks.AppendLine($"{tokens}   ·   {card.Attempt} attempts   ·   {card.Title}");
        }
        var started = cards.Where(t => t.Attempt > 0).ToArray();
        var done = started.Count(t => t.Stage == Stage.Done);
        var hours = started.Where(t => t.CompletedAt != null && t.StartedAt != null)
            .Select(t => (t.CompletedAt!.Value - t.StartedAt!.Value).TotalHours).ToArray();
        var report = new StringBuilder();
        report.AppendLine($"Done {done}/{started.Length} · Blocked {started.Count(t => t.Stage == Stage.Blocked)}");
        report.AppendLine($"Delivered automatically {automatic} · Extra attempts {started.Sum(t => t.Attempt - 1)}");
        if (hours.Length > 0) report.AppendLine($"Mean last completed attempt {hours.Average():F2} hours");
        report.AppendLine($"\nRecorded tokens · {recorded}/{started.Length} cards with counters");
        report.AppendLine($"Today {Period(0, 1):N0} · Yesterday {Period(1, 1):N0}");
        report.AppendLine($"Last 7 days {Period(0, WEEK):N0} · Previous 7 days {Period(WEEK, WEEK):N0}");
        report.AppendLine("\nBy agent and requested model");
        foreach (var entry in agents.OrderByDescending(e => e.Value))
            report.AppendLine($"{entry.Value:N0}   ·   {entry.Key}");
        report.AppendLine("\nBy task").Append(tasks);
        return report.ToString();

        long Period(int offset, int length) => days.Where(e => now.DayNumber - e.Key.DayNumber >= offset &&
            now.DayNumber - e.Key.DayNumber < offset + length).Sum(e => e.Value);
    }

    private static bool Delivered(Entry entry) => entry.Context?.Kind == EventKind.AutomaticDelivery ||
        entry.Context == null && entry.Source == "Delivery" &&
        (entry.Text == "Merged and verified." ||
            entry.Text.StartsWith("Merged and verified. Check worktree cleanup.", StringComparison.Ordinal));

    private const int WEEK = 7;
}
