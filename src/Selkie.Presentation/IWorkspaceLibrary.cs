namespace Selkie.Presentation;

/// <summary>
/// Loads shared desktop preferences and atomically saves editor state.
/// </summary>
public interface IWorkspaceLibrary
{
    Abstractions.IAttachmentStore Attachments { get; }
    WorkspaceData Data { get; }

    /// <summary>
    /// Persists the current workspace state.
    /// </summary>
    void Save();
}
