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
internal sealed record BoardSnapshot(long Version, ImmutableArray<Project> Projects, ImmutableArray<WorkItem> Tasks);
