namespace Selkie.Presentation;

/// <summary>
/// Delivers a local attention event according to the user's notification preferences.
/// </summary>
public interface INotificationProvider
{
    /// <summary>
    /// Surfaces a task requiring a decision.
    /// </summary>
    /// <param name="alert">
    /// Project, task and reason for attention.
    /// </param>
    void Notify(TaskAlert alert);
}
