namespace Selkie.Models.Board;

/// <summary>
/// Counts additional reported tokens per thread, excluding unknown prior usage on resumed conversations.
/// </summary>
public sealed class UsageCounter
{
    /// <summary>
    /// Accumulates one cumulative update and returns the incremental total.
    /// </summary>
    /// <param name="context">
    /// Report from a single provider thread.
    /// </param>
    public long Add(EventContext context)
    {
        if (context.Total is not { Total: >= 0 } counts) return 0;
        var before = _totals.GetValueOrDefault(context.ThreadId, context.Resumed ? counts.Total : 0);
        if (context.Resumed && !_totals.ContainsKey(context.ThreadId)) Partial = true;
        var delta = Math.Max(0, counts.Total - before);
        _totals[context.ThreadId] = Math.Max(before, counts.Total);
        Total = checked(Total + delta);
        return delta;
    }

    public long Total { get; private set; }
    public bool Partial { get; private set; }
    private readonly Dictionary<string, long> _totals = [];
}
