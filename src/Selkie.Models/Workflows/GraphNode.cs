namespace Selkie.Models.Workflows;

/// <summary>
/// A positioned workflow operation with its own immutable execution settings.
/// </summary>
public sealed record GraphNode
{
    internal void Validate()
    {
        if (Id < 1 || !Enum.IsDefined(Kind) || X is < 0 or > MAX_POSITION || Y is < 0 or > MAX_POSITION)
            throw new ArgumentException("Invalid node identifier, type or position.");
        ArgumentException.ThrowIfNullOrWhiteSpace(Label);
        ArgumentNullException.ThrowIfNull(Prompt);
        if (UsesAgent(Kind) != (Profile != null))
            throw new ArgumentException($"Check the agent assignment on {Label}.");
        Profile?.Validate();
        if (Kind is NodeKind.Check or NodeKind.Release && Profile!.Access != ProfileAccess.ReadOnly)
            throw new ArgumentException($"{Label} requires a read-only profile.");
        if (Retries is < 0 or > Workflow.MAX_RETRIES)
            throw new ArgumentException($"Choose 0 to {Workflow.MAX_RETRIES} retries for {Label}.");
    }

    /// <summary>
    /// Indicates whether the operation consumes an agent turn.
    /// </summary>
    /// <param name="kind">
    /// Operation to inspect.
    /// </param>
    public static bool UsesAgent(NodeKind kind) =>
        kind is NodeKind.Implement or NodeKind.Agent or NodeKind.Check or NodeKind.Release;

    /// <summary>
    /// Indicates whether a negative result can be routed to a correction branch.
    /// </summary>
    /// <param name="kind">
    /// Operation to inspect.
    /// </param>
    public static bool CanFail(NodeKind kind) =>
        kind is NodeKind.Check or NodeKind.Approval or NodeKind.Build or NodeKind.Test or NodeKind.Plugin or NodeKind.Join;

    public required int Id { get; init; }
    public required NodeKind Kind { get; init; }
    public required string Label { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public AgentProfile? Profile { get; init; }
    public string Prompt { get; init; } = "";
    public int Retries { get; init; } = 1;

    public const int MAX_POSITION = 4000;
}
