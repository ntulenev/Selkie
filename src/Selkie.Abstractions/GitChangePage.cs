namespace Selkie.Abstractions;

/// <summary>
/// A bounded window of changed paths with the total number of matching change records.
/// </summary>
public sealed record GitChangePage
{
    public required GitChange[] Files { get; init; }
    public required int Total { get; init; }
    public required IReadOnlyDictionary<string, int> Directories { get; init; }
    public const int SIZE = 250;
}
