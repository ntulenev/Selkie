using System.Collections.Immutable;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// A committed view of the board that can be read while SQLite is busy.
/// </summary>
/// <param name="Version">
/// State revision represented by these collections.
/// </param>
/// <param name="Projects">
/// Registered projects ordered by name.
/// </param>
/// <param name="Tasks">
/// Immutable task snapshots at this revision.
/// </param>
internal sealed record BoardSnapshot(long Version, ImmutableArray<Project> Projects, ImmutableArray<WorkItem> Tasks)
{
    internal IReadOnlyList<WorkItem> ForProject(ProjectId id) => _ordered.GetOrAdd(id, project =>
        Tasks.Where(item => item.ProjectId == project).OrderBy(item => item.Stage)
            .ThenByDescending(item => item.Priority).ThenBy(item => item.Position).ToImmutableArray());

    private readonly System.Collections.Concurrent.ConcurrentDictionary<ProjectId, ImmutableArray<WorkItem>> _ordered = [];
}
