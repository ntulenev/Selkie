using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Converts cumulative thread counters to task and attempt usage without counting subtotals twice.
/// </summary>
public sealed partial class UsageViewModel : ObservableObject
{
    internal void Update(IReadOnlyList<AttemptSummary> attempts)
    {
        if (attempts.Count == 0) return;
        var current = attempts[0];
        if (current.Checkpoint is { Total: { } total } checkpoint)
        {
            var previous = attempts.ElementAtOrDefault(1)?.Checkpoint;
            var baseline = !checkpoint.Resumed ? new TokenCounts() :
                previous?.ThreadId == checkpoint.ThreadId && attempts[1].Number == current.Number - 1
                    ? previous.Total : null;
            if (baseline != null && total.Total >= baseline.Total && total.Input >= baseline.Input &&
                total.Output >= baseline.Output && total.Cached >= baseline.Cached &&
                total.Reasoning >= baseline.Reasoning)
            {
                current.Counts = new TokenCounts
                {
                    Input = total.Input - baseline.Input, Cached = total.Cached - baseline.Cached,
                    Output = total.Output - baseline.Output, Reasoning = total.Reasoning - baseline.Reasoning,
                    Total = total.Total - baseline.Total
                };
            }
            else current.Counts = null;
            current.Usage = current.Counts == null ? UNAVAILABLE : Describe(current.Counts);
        }
        var known = attempts.Select(a => a.Counts).OfType<TokenCounts>().ToArray();
        TaskUsage = known.Length == 0 ? UNAVAILABLE : Describe(new TokenCounts
        {
            Input = known.Sum(t => t.Input), Cached = known.Sum(t => t.Cached), Output = known.Sum(t => t.Output),
            Reasoning = known.Sum(t => t.Reasoning), Total = known.Sum(t => t.Total)
        }) + (known.Length < attempts.Count ? "   ·   partial" : "");
    }

    internal static string DescribeLimits(IReadOnlyList<RateWindow> windows) =>
        windows.Count == 0 ? "Account limits unavailable" : string.Join("     /     ", windows.Select(w =>
        {
            var duration = w.Minutes is { } minutes ? TimeSpan.FromMinutes(minutes) : TimeSpan.Zero;
            var window = duration.TotalDays >= 1 ? $"{duration.TotalDays:g}d" :
                duration.TotalHours >= 1 ? $"{duration.TotalHours:g}h" : $"{duration.TotalMinutes:g}m";
            var reset = w.Resets is { } time ? $"   ·   resets {time.LocalDateTime:ddd HH:mm}" : "";
            return $"{(duration == TimeSpan.Zero ? "Codex" : window)}   {w.UsedPercent}% used{reset}";
        }));

    private static string Describe(TokenCounts counts) =>
        $"{counts.Total:N0} tokens    ·    {counts.Input:N0} input ({counts.Cached:N0} cached)    ·    " +
        $"{counts.Output:N0} output ({counts.Reasoning:N0} reasoning)";

    [ObservableProperty] public partial string TaskUsage { get; set; } = UNAVAILABLE;
    internal const string UNAVAILABLE = "Token usage unavailable";
}
