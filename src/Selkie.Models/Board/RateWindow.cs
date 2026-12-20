namespace Selkie.Models.Board;

/// <summary>
/// Account usage for a rolling window reported by Codex.
/// </summary>
public sealed record RateWindow
{
    public int? Minutes { get; init; }
    public int UsedPercent { get; init; }
    public DateTimeOffset? Resets { get; init; }
}
