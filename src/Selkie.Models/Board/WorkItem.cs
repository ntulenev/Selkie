namespace Selkie.Models.Board;

/// <summary>
/// Persistent task snapshot with optional per-task execution overrides.
/// </summary>
public sealed record WorkItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ProjectId { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = "";
    public Priority Priority { get; init; } = Priority.Normal;
    public long Position { get; init; }
    public Stage Stage { get; init; }
    public string Model { get; init; } = "";
    public string Effort { get; init; } = "";
    public string Instructions { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? StartedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public string? ThreadId { get; init; }
    public string? Result { get; init; }
    public Block Block { get; init; }
    public string? Reason { get; init; }
    public int Attempt { get; init; }
}
