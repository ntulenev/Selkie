using Selkie.Models.Board;

namespace Selkie.Models.Projects;

/// <summary>
/// References explicit commit identities so changes to the checkout invalidate confirmations.
/// </summary>
public sealed record RepositoryRequest
{
    public RepositoryOperation Operation { get; init; }
    public string Head { get; init; } = "";
    public string Branch { get; init; } = "";
    public string Tag { get; init; } = "";
    public string Destination { get; init; } = "";
    public string From { get; init; } = "";
    public string To { get; init; } = "";
    public WorkItem? Card { get; init; }
}
