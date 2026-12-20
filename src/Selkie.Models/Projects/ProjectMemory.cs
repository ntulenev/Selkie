using System.Collections.Immutable;

namespace Selkie.Models.Projects;

/// <summary>
/// Architecture, historical decisions and consent to share accepted outcomes with future agents.
/// </summary>
public sealed record ProjectMemory
{
    /// <summary>
    /// Verifies project memory before it can become agent context.
    /// </summary>
    public void Validate()
    {
        if (Architecture == null || Architecture.Length > MAX_ARCHITECTURE)
            throw new ArgumentException($"Limit the architecture description to {MAX_ARCHITECTURE} characters.");
        if (Decisions.IsDefault) throw new ArgumentException("The decision list is missing.");
        foreach (var decision in Decisions)
        {
            ArgumentNullException.ThrowIfNull(decision);
            decision.Validate();
        }
    }

    public string Architecture { get; init; } = "";
    public ImmutableArray<ArchitectureDecision> Decisions { get; init; } = [];
    public bool ShareSummaries { get; init; }
    public const int MAX_ARCHITECTURE = 4000;
}
