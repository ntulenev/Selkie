namespace Selkie.Abstractions;

/// <summary>
/// A slice of the selected history independent of the working tree.
/// </summary>
public sealed record GitTimeline
{
    public required GitCommit[] Commits { get; init; }
    public required bool More { get; init; }
}
