using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Proposes only the memory fields of a project and edits keyed by the original accepted task snapshots.
/// </summary>
public sealed record MemoryChange
{
    public required Project Original { get; init; }
    public required string Stack { get; init; }
    public required string Guidelines { get; init; }
    public required string Notes { get; init; }
    public required ProjectMemory Knowledge { get; init; }
    public IReadOnlyDictionary<WorkItem, string?> Summaries { get; init; } = new Dictionary<WorkItem, string?>();
}
