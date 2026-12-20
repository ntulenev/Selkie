namespace Selkie.Abstractions;

/// <summary>
/// A slice of the selected history with local checkout status.
/// </summary>
public sealed record GitTimeline
{
    public required GitCommit[] Commits { get; init; }
    public required bool More { get; init; }
    public required string Checkout { get; init; }
    public required string[] Pending { get; init; }
}
