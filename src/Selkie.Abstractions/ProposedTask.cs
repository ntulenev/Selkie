using System.Collections.Immutable;

namespace Selkie.Abstractions;

/// <summary>
/// Read-only task suggestion with one-based dependencies and no authority to grant permissions.
/// </summary>
public sealed record ProposedTask
{
    public required string Title { get; init; }
    public string Description { get; init; } = "";
    public string Criteria { get; init; } = "";
    public string Instructions { get; init; } = "";
    public string Workflow { get; init; } = "";
    public string Roadmap { get; init; } = "";
    public string Priority { get; init; } = "Normal";
    public string Model { get; init; } = "";
    public string Effort { get; init; } = "";
    public ImmutableArray<int> DependsOn { get; init; } = [];
}
