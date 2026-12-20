namespace Selkie.Presentation;

/// <summary>
/// Desktop interactions requested by presentation commands.
/// </summary>
public interface IDesktopActions
{
    /// <summary>
    /// Returns the selected checkout root, or null when cancelled.
    /// </summary>
    string? PickRepository();

    /// <summary>
    /// Selects local reference documents and images for a task.
    /// </summary>
    IReadOnlyList<string> PickFiles();

    /// <summary>
    /// Asks before removing a task and its transcript.
    /// </summary>
    /// <param name="title">
    /// Selected task title.
    /// </param>
    bool ConfirmDeletion(string title);

    /// <summary>
    /// Reports a failure outside the editor.
    /// </summary>
    /// <param name="message">
    /// User-facing explanation.
    /// </param>
    void ReportError(string message);
}
