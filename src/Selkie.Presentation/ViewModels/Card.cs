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
public sealed record Card(WorkItem Task, bool Selected)
{
    public string Status => Task.Stage switch
    {
        Stage.Todo => "Queued",
        Stage.InProgress => "Running",
        Stage.Blocked => Task.Block.ToString(),
        Stage.Review => "Ready",
        _ => "Accepted"
    };
}
