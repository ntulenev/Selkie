namespace Selkie.Abstractions;

/// <summary>
/// Branch label and visible pending paths from a single status read.
/// </summary>
public sealed record GitStatus
{
    public required string Checkout { get; init; }
    public required string[] Pending { get; init; }
    public required bool More { get; init; }
}
