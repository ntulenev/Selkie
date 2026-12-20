using Selkie.Models.Workflows;

namespace Selkie.Models.Projects;

/// <summary>
/// Project-wide limits applied independently of the selected task template.
/// </summary>
public sealed record ExecutionPolicy
{
    /// <summary>
    /// Rejects invalid limits before a project can be used by the scheduler.
    /// </summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Access)) throw new ArgumentException("Choose a valid project access limit.");
        if (Corrections is < 0 or > MAX_CORRECTIONS)
            throw new ArgumentException($"Allow at most {MAX_CORRECTIONS} automatic fixes.");
    }

    public ProfileAccess Access { get; init; } = ProfileAccess.Task;
    public bool RequireSandbox { get; init; }
    public int Corrections { get; init; }

    private const int MAX_CORRECTIONS = 2;
}
