using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Models.Ideas;

/// <summary>
/// An editable proposal, kept separate from runnable work until the user approves it.
/// </summary>
public sealed record IdeaTask
{
    /// <summary>
    /// Resolves proposal numbers against the reviewed order and validates each new card.
    /// </summary>
    /// <param name="project">
    /// Project that owns this idea.
    /// </param>
    /// <param name="earlier">
    /// Cards already constructed in this batch.
    /// </param>
    public WorkItem Build(ProjectId project, IReadOnlyList<WorkItem> earlier)
    {
        if (!Enum.IsDefined(Priority)) throw new ArgumentException("Choose a valid priority.");
        ArgumentException.ThrowIfNullOrWhiteSpace(Description);
        ArgumentException.ThrowIfNullOrWhiteSpace(Criteria);
        var ids = new List<WorkItemId>();
        foreach (var value in Prerequisites.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(value, out var index) || index < 1 || index > earlier.Count)
                throw new ArgumentException($"Task {earlier.Count + 1} can only depend on earlier tasks.");
            ids.Add(earlier[index - 1].Id);
        }
        var body = $"{Description.Trim()}\n\n## Acceptance criteria\n\n{Criteria.Trim()}";
        return new WorkItem(project, Title).Edit(Title, body, Priority, Model, Effort, Instructions)
            .WithDependencies(ids).WithWorkflow(Workflow);
    }

    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Criteria { get; init; } = "";
    public string Instructions { get; init; } = "";
    public string Prerequisites { get; init; } = "";
    public Priority Priority { get; init; } = Priority.Normal;
    public string Model { get; init; } = "";
    public string Effort { get; init; } = "";
    public Workflow? Workflow { get; init; }
}
