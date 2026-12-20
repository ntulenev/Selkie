namespace Selkie.Models.Board;

/// <summary>
/// Correlates streamed fragments and their final values within a single Codex turn.
/// </summary>
public sealed record EventContext
{
    public required string ThreadId { get; init; }
    public required string TurnId { get; init; }
    public int? NodeId { get; init; }
    public string? NodeStatus { get; init; }
    public string? ItemId { get; init; }
    public bool Resumed { get; init; }
    public TokenCounts? Total { get; init; }
    public EventKind Kind { get; init; }
}
