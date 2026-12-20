namespace Selkie.Models.Board;

/// <summary>
/// Bounded chronological window of the execution log.
/// </summary>
/// <param name="Rows">
/// Oldest to newest event in the requested window.
/// </param>
/// <param name="Older">
/// Whether earlier rows exist.
/// </param>
/// <param name="Newer">
/// Whether later rows exist.
/// </param>
public sealed record HistoryPage(IReadOnlyList<Entry> Rows, bool Older, bool Newer)
{
    public IReadOnlyDictionary<int, string> NodeStates { get; init; } = new Dictionary<int, string>();
    public const int SIZE = 256;
}
