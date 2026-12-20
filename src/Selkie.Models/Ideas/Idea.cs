using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Models.Ideas;

/// <summary>
/// Versioned project discussion that survives multiple implementation rounds.
/// </summary>
public sealed record Idea
{
    /// <summary>
    /// Makes a new, unsaved planning session with a restricted profile.
    /// </summary>
    /// <param name="project">
    /// Owning project.
    /// </param>
    /// <param name="architect">
    /// Selected planning profile.
    /// </param>
    public static Idea Start(ProjectId project, AgentProfile architect) => new()
    {
        ProjectId = project,
        Draft = new IdeaDraft { Architect = architect with { Access = ProfileAccess.ReadOnly } }
    };

    /// <summary>
    /// Validates the snapshot and advances its optimistic revision before storage.
    /// </summary>
    public Idea Next()
    {
        Draft.Validate();
        return this with { Revision = checked(Revision + 1), Updated = DateTime.UtcNow };
    }

    public IdeaId Id { get; private init; } = IdeaId.New();
    public required ProjectId ProjectId { get; init; }
    public required IdeaDraft Draft { get; init; }
    public int Revision { get; private init; }
    public DateTime Updated { get; private init; } = DateTime.UtcNow;
}
