namespace Selkie.Presentation;

/// <summary>
/// Loads shared desktop preferences and atomically saves editor state.
/// </summary>
public interface IWorkspaceLibrary
{
    Abstractions.IAttachmentStore Attachments { get; }
    WorkspaceData Data { get; }

    /// <summary>
    /// Commits edited application defaults before exposing them to the live workspace.
    /// </summary>
    /// <param name="proposed">
    /// Snapshot containing only the proposed default values to apply.
    /// </param>
    Task SaveDefaultsAsync(WorkspaceData proposed);

    /// <summary>
    /// Queues a snapshot and completes when it or a newer snapshot is durable.
    /// </summary>
    Task SaveAsync();

    /// <summary>
    /// Queues a preference change and reports failure through the desktop host.
    /// </summary>
    void RequestSave();
}
