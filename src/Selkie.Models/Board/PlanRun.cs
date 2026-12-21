using System.Collections.Immutable;

namespace Selkie.Models.Board;

/// <summary>
/// Records the last approved selection so it can be inspected or resumed after restarting.
/// </summary>
public sealed record PlanRun
{
    /// <summary>
    /// Checks the persisted bounds and unique membership.
    /// </summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || Cards.IsDefaultOrEmpty || Cards.Length > MaxCards ||
            Cards.Any(id => id == null) || Cards.Distinct().Count() != Cards.Length ||
            Tokens < 0 || Tokens > MaxBudget)
            throw new ArgumentException("Select 1–50 unique tasks and a token limit from 0 to 100,000,000.");
    }

    public required ImmutableArray<WorkItemId> Cards { get; init; }
    public PlanMode Mode { get; init; }
    public long Tokens { get; init; }
    public DateTimeOffset Started { get; init; }
    public const int MaxCards = 50;
    private const long MaxBudget = 100_000_000;
}
