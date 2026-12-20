namespace Selkie.Presentation;

/// <summary>
/// Refresh contract used by the desktop dispatcher.
/// </summary>
public interface IBoardScreen
{
    /// <summary>
    /// Observes new task transitions and transcript entries.
    /// </summary>
    void RefreshIfChanged();

    event Action<TaskAlert>? Attention;

    /// <summary>
    /// Navigates to a task unless a draft is open or the task has been deleted.
    /// </summary>
    /// <param name="alert">
    /// Task chosen from a desktop notification.
    /// </param>
    void OpenAlert(TaskAlert alert);
}
