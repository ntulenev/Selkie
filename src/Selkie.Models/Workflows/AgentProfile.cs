namespace Selkie.Models.Workflows;

/// <summary>
/// Reusable instructions and execution settings for a Codex role.
/// </summary>
public sealed record AgentProfile
{
    /// <summary>
    /// Rejects incomplete or ambiguous settings before dispatch.
    /// </summary>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(Instructions);
        ArgumentNullException.ThrowIfNull(Skills);
        ArgumentNullException.ThrowIfNull(Model);
        ArgumentNullException.ThrowIfNull(Effort);
        if (!Enum.IsDefined(Access)) throw new ArgumentException("Choose a valid profile permission.");
        if (SkillNames().Any(name => name.Any(char.IsWhiteSpace)))
            throw new ArgumentException("Separate skill names with commas.");
    }

    /// <summary>
    /// Returns unique Codex skill names in the specified order.
    /// </summary>
    public IEnumerable<string> SkillNames() =>
        Skills.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct();

    public required string Name { get; init; }
    public required string Instructions { get; init; }
    public string Model { get; init; } = "";
    public string Effort { get; init; } = "";
    public string Skills { get; init; } = "";
    public ProfileAccess Access { get; init; }
}
