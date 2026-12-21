using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation;

/// <summary>
/// A task that needs attention, with its originating project for navigation.
/// </summary>
/// <param name="Project">
/// Project containing the task.
/// </param>
/// <param name="Item">
/// Task state at notification time.
/// </param>
public sealed record TaskAlert(Project Project, WorkItem Item)
{
    public TaskAccess Access => new(Item, Project.Policy);
    public string Status => Item.Stage == Stage.Review ? "Ready for review" : Item.Block switch
    {
        Block.Approval => "Approval needed",
        Block.Question => "Question for you",
        Block.Interrupted => "Interrupted",
        _ => "Task failed"
    };
}
