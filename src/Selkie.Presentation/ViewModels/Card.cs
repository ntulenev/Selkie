using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Presentation of one task in its board lane.
/// </summary>
/// <param name="Task">
/// Durable task snapshot.
/// </param>
/// <param name="Selected">
/// Whether the details pane shows this card.
/// </param>
/// <param name="Policy">
/// Current access limits for the project.
/// </param>
public sealed record Card(WorkItem Task, bool Selected, Selkie.Models.Projects.ExecutionPolicy Policy)
{
    public TaskAccess Access => new(Task, Policy);

    public string Status => Task.Stage switch
    {
        Stage.Todo => "Queued",
        Stage.InProgress => "Running",
        Stage.Blocked => Task.Block.ToString(),
        Stage.Review => "Ready",
        _ => "Accepted"
    };
}
