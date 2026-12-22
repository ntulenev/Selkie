namespace Selkie.Models.Board;

/// <summary>
/// Describes current automatic scheduling holds without exposing the live worker collection.
/// </summary>
public sealed record DispatchStatus
{
    public string Hold { get; init; } = "";
    public PlanRun? Plan { get; init; }
    public bool ProjectBusy { get; init; }
}
