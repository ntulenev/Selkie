using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Selkie.Models.Board;

/// <summary>
/// A local input identified by its absolute path and the content approved when attached.
/// </summary>
public sealed record TaskAttachment
{
    /// <summary>
    /// Restores an attachment reference without reading the file.
    /// </summary>
    /// <param name="path">
    /// Absolute local file path.
    /// </param>
    /// <param name="digest">
    /// Fingerprint of the approved bytes.
    /// </param>
    public TaskAttachment(string path, string digest)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(digest);
        if (!System.IO.Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Choose a local file.");
        Path = path;
        Digest = digest;
    }

    /// <summary>
    /// Validates an input and records its fingerprint.
    /// </summary>
    /// <param name="path">
    /// File selected in the editor.
    /// </param>
    /// <param name="bytes">
    /// File contents at selection time.
    /// </param>
    public static TaskAttachment Create(string path, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var file = new TaskAttachment(path, Convert.ToHexString(SHA256.HashData(bytes)));
        file.Verify(bytes);
        return file;
    }

    /// <summary>
    /// Rejects changed inputs, binary documents and oversized attachments before a turn.
    /// </summary>
    /// <param name="bytes">
    /// Current contents of the local file.
    /// </param>
    public void Verify(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (Digest != Convert.ToHexString(SHA256.HashData(bytes)))
            throw new InvalidDataException($"{Name} changed. Remove it and attach it again to approve the new file.");
        if (bytes.Length == 0 || bytes.Length > MAX_BYTES)
            throw new InvalidDataException("Choose a nonempty file up to 4 MiB.");
        if (ImageType != null) return;
        if (bytes.Length > MAX_TEXT_BYTES || bytes.Contains((byte)0))
            throw new InvalidDataException("Choose a UTF-8 text file up to 128 KiB or a PNG, JPEG or WebP image.");
        _ = new UTF8Encoding(false, true).GetCharCount(bytes);
    }

    /// <summary>
    /// Checks the same attachment limits for edited tasks, saved drafts and restored history.
    /// </summary>
    /// <param name="files">
    /// One input or message attachment list.
    /// </param>
    /// <param name="imagesOnly">
    /// Require image references for review feedback.
    /// </param>
    public static void ValidateSet(IReadOnlyCollection<TaskAttachment> files, bool imagesOnly = false)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count > MAX_COUNT) throw new ArgumentException($"Attach up to {MAX_COUNT} files.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            ArgumentNullException.ThrowIfNull(file);
            if (imagesOnly && file.ImageType == null) throw new ArgumentException("Attach images only.");
            if (!paths.Add(file.Path)) throw new ArgumentException("This file is already attached.");
        }
    }

    public string Path { get; }
    public string Digest { get; }
    [JsonIgnore] public string Name => System.IO.Path.GetFileName(Path);
    [JsonIgnore] public string? ImageType => System.IO.Path.GetExtension(Path).ToLowerInvariant() switch
    {
        ".png" => "png",
        ".jpg" or ".jpeg" => "jpeg",
        ".webp" => "webp",
        _ => null
    };

    public const int MAX_COUNT = 5;
    public const int MAX_BYTES = 4 * 1024 * 1024;
    private const int MAX_TEXT_BYTES = 128 * 1024;
}
