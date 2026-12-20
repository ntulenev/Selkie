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
}
