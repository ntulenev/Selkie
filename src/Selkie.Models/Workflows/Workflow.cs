namespace Selkie.Models.Workflows;

/// <summary>
/// Immutable snapshot of the ordered roles, approval gates and limits for one task.
/// </summary>
public sealed record Workflow
{
    /// <summary>
    /// Checks permissions, gates and whether the budget covers a successful first pass.
    /// </summary>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        ArgumentNullException.ThrowIfNull(Developer);
        Graph?.Validate();
        if (Graph != null && Graph.Nodes.Single(n => n.Kind == NodeKind.Implement).Profile != Developer)
            throw new ArgumentException("The primary profile must match the implementation node.");
        var roles = new[] { Architect, Developer, Documentation, Reviewer, Quality, Release };
        foreach (var role in roles) role?.Validate();
        if (new[] { Architect, Reviewer, Quality, Release }.Any(p => p is { Access: not ProfileAccess.ReadOnly }))
            throw new ArgumentException("Planning, review, QA and release preparation require read-only profiles.");
        if (ApprovePlan && Architect == null) throw new ArgumentException("Plan approval requires an architect.");
        if (Retries is < 0 or > MAX_RETRIES)
            throw new ArgumentException($"Choose 0 to {MAX_RETRIES} automatic corrections.");
        var minimum = Graph?.TurnsFrom(Graph.Nodes.Single(n => n.Kind == NodeKind.Start))
            ?? MinimumTurns(true, false);
        if (Turns < minimum || Turns > MAX_TURNS)
            throw new ArgumentException($"Choose {minimum} to {MAX_TURNS} agent turns.");
        if (Minutes is < 1 or > MAX_MINUTES)
            throw new ArgumentException($"Choose 1 to {MAX_MINUTES} minutes.");
    }

    /// <summary>
    /// Counts all turns needed for a passing round including release preparation and project review.
    /// </summary>
    /// <param name="first">
    /// Include initial planning before the first round.
    /// </param>
    /// <param name="review">
    /// Include the independent project review selected outside this workflow.
    /// </param>
    public int MinimumTurns(bool first, bool review) =>
        new[] { first ? Architect : null, Developer, Documentation, Reviewer, Quality, Release }
            .Count(role => role != null) + (review ? 1 : 0);

    public WorkflowGraph? Graph { get; init; }
    public required string Name { get; init; }
    public required AgentProfile Developer { get; init; }
    public AgentProfile? Architect { get; init; }
    public AgentProfile? Reviewer { get; init; }
    public AgentProfile? Quality { get; init; }
    public AgentProfile? Documentation { get; init; }
    public AgentProfile? Release { get; init; }
    public bool ApprovePlan { get; init; }
    public int Retries { get; init; } = 1;
    public int Turns { get; init; } = 12;
    public int Minutes { get; init; } = 60;

    public const int MAX_RETRIES = 5;
    public const int MAX_TURNS = 40;
    public const int MAX_MINUTES = 480;
}
