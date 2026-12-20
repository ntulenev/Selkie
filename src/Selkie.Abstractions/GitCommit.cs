namespace Selkie.Abstractions;

/// <summary>
/// One immutable commit and its direct parents in repository topological order.
/// </summary>
public sealed record GitCommit
{
    public required string Id { get; init; }
    public required string[] Parents { get; init; }
    public required string Author { get; init; }
    public required DateTimeOffset Authored { get; init; }
    public required string References { get; init; }
    public required string Subject { get; init; }
}
