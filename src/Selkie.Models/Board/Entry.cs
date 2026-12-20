namespace Selkie.Models.Board;

/// <summary>
/// Chronological history of one task, including streamed agent output.
/// </summary>
public sealed class Entry
{
    public EventContext? Context { get; init; }
    public long Id { get; init; }
    public required WorkItemId WorkItemId { get; init; }
    public int Attempt { get; init; }
    public DateTime At { get; init; } = DateTime.UtcNow;
    public required string Source { get; init; }
    public required string Text { get; init; }
}
