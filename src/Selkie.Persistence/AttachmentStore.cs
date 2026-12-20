using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Persistence;

/// <summary>
/// Stores clipboard images separately from ordinary user-selected attachments.
/// </summary>
public sealed class AttachmentStore : IAttachmentStore
{
    /// <summary>
    /// Locates the private image folder beside the workspace.
    /// </summary>
    /// <param name="options">
    /// Configured local board path.
    /// </param>
    public AttachmentStore(IOptions<StorageOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _folder = Path.ChangeExtension(options.Value.FilePath, "workspace.screenshots");
    }

    /// <inheritdoc/>
    public string PathFor(Guid id) => Path.Combine(_folder, $"Screenshot-{id:N}.png");

    /// <inheritdoc/>
    public TaskAttachment Read(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > TaskAttachment.MAX_BYTES) throw new ArgumentException("Choose files up to 4 MiB each.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return TaskAttachment.Create(path, bytes);
    }

    /// <inheritdoc/>
    public TaskAttachment Create(Guid id, byte[] png)
    {
        var file = TaskAttachment.Create(PathFor(id), png);
        if (Directory.CreateDirectory(_folder).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The screenshot folder cannot be a link.");
        using var stream = new FileStream(file.Path, FileMode.CreateNew, FileAccess.Write);
        stream.Write(png);
        return file;
    }

    /// <inheritdoc/>
    public bool TryRemove(Guid id, string digest)
    {
        var path = PathFor(id);
        try
        {
            if (Directory.Exists(_folder) && File.GetAttributes(_folder).HasFlag(FileAttributes.ReparsePoint))
                return false;
            if (!File.Exists(path)) return true;
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) || Read(path).Digest != digest)
                return false;
            File.Delete(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException)
        {
            return false;
        }
    }

    private readonly string _folder;
}
