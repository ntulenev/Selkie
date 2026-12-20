namespace Selkie.Models.Board;

/// <summary>
/// Provider token counters. Cached and reasoning counts overlap other components.
/// </summary>
public sealed record TokenCounts
{
    public long Input { get; init; }
    public long Cached { get; init; }
    public long Output { get; init; }
    public long Reasoning { get; init; }
    public long Total { get; init; }
}
