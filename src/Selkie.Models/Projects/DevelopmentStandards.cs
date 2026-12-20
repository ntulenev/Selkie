namespace Selkie.Models.Projects;

/// <summary>
/// Reusable project guidance and the Codex skills needed to follow it.
/// </summary>
public sealed record DevelopmentStandards
{
    /// <summary>
    /// Rejects missing values and malformed skill names before saving a project or preset.
    /// </summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Stack);
        ArgumentNullException.ThrowIfNull(Guidelines);
        ArgumentNullException.ThrowIfNull(Skills);
        if (SkillNames().Any(name => name.Any(char.IsWhiteSpace)))
            throw new ArgumentException("Separate project skill names with commas.");
    }

    /// <summary>
    /// Resolves the ordered names used to find enabled skills in the local Codex installation.
    /// </summary>
    public IEnumerable<string> SkillNames() =>
        Skills.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct();

    /// <summary>
    /// Includes the chosen stack and development standards in agent instructions.
    /// </summary>
    /// <param name="instructions">
    /// Additional instructions specific to the project.
    /// </param>
    public string Apply(string instructions) => string.Join("\n\n", new[]
    {
        string.IsNullOrWhiteSpace(Stack) ? "" : $"Technology stack: {Stack}",
        Guidelines, instructions
    }.Where(part => !string.IsNullOrWhiteSpace(part)));

    public string Stack { get; init; } = "";
    public string Guidelines { get; init; } = "";
    public string Skills { get; init; } = "";
}
