using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Selection, editor inputs and dispatcher callbacks needed by task commands.
/// </summary>
internal interface ITaskInteraction
{
    /// <summary>
    /// Runs a serialized change and refreshes the board on completion.
    /// </summary>
    /// <param name="change">
    /// Board operation to run on the worker.
    /// </param>
    /// <param name="after">
    /// Optional dispatcher callback after success.
    /// </param>
    Task ChangeAsync(Action change, Action? after = null);

    /// <summary>
    /// Clears the selection after deleting a task.
    /// </summary>
    void Deleted();

    /// <summary>
    /// Clears the submitted feedback and its attachments.
    /// </summary>
    /// <param name="id">
    /// Task that accepted the follow-up.
    /// </param>
    /// <param name="text">
    /// Submitted message.
    /// </param>
    /// <param name="files">
    /// Submitted images.
    /// </param>
    void FeedbackSent(WorkItemId id, string text, IReadOnlyList<TaskAttachment> files);

    WorkItem? Selected { get; }
    string Answer { get; }
    string Feedback { get; }
    IEnumerable<TaskAttachment> Files { get; }
}
