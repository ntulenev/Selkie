namespace Selkie.Abstractions;

/// <summary>
/// A literal repository path and optional rename origin for one commit.
/// </summary>
public sealed record GitChange
{
    public required string Path { get; init; }
    public required string Status { get; init; }
    public required string? Previous { get; init; }
}
