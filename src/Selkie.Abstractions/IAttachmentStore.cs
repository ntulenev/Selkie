using Selkie.Models.Board;

namespace Selkie.Abstractions;

/// <summary>
/// Isolates external file reads and ownership checks for managed clipboard images.
/// </summary>
public interface IAttachmentStore
{
    /// <summary>
    /// Reads and validates a bounded local attachment.
    /// </summary>
    /// <param name="path">
    /// Absolute file chosen by the user.
    /// </param>
    TaskAttachment Read(string path);

    /// <summary>
    /// Creates a new private clipboard file.
    /// </summary>
    /// <param name="id">
    /// Random identifier for a new file.
    /// </param>
    /// <param name="png">
    /// Encoded image bytes.
    /// </param>
    TaskAttachment Create(Guid id, byte[] png);

    /// <summary>
    /// Deletes an unchanged managed file or confirms it no longer exists.
    /// </summary>
    /// <param name="id">
    /// Registered image identifier.
    /// </param>
    /// <param name="digest">
    /// Original fingerprint of the owned file.
    /// </param>
    bool TryRemove(Guid id, string digest);

    /// <summary>
    /// Resolves a managed file name inside the workspace.
    /// </summary>
    /// <param name="id">
    /// Registered image identifier.
    /// </param>
    string PathFor(Guid id);
}
