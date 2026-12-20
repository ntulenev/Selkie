using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Selkie.Persistence;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Stores local editor state beside the board using atomic file replacement.
/// </summary>
public sealed class WorkspaceLibrary : IWorkspaceLibrary
{
    /// <summary>
    /// Loads saved preferences and drafts when available.
    /// </summary>
    /// <param name="storage">
    /// Validated local board location.
    /// </param>
    /// <param name="attachments">
    /// Managed image storage for this workspace.
    /// </param>
    public WorkspaceLibrary(IOptions<StorageOptions> storage, Abstractions.IAttachmentStore attachments)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(attachments);
        Attachments = attachments;
        _path = Path.ChangeExtension(storage.Value.FilePath, ".workspace.json");
        Data = new WorkspaceData();
        if (!File.Exists(_path)) return;
        try
        {
            Data = ReadValidated(_path);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            File.Move(_path, $"{_path}.{Guid.NewGuid():N}.invalid");
        }
    }

    internal static WorkspaceData ReadValidated(string path)
    {
        var data = JsonSerializer.Deserialize<WorkspaceData>(File.ReadAllText(path), _reader)
            ?? throw new JsonException("Missing workspace.");
        data.Validate();
        return data;
    }

    /// <inheritdoc/>
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Data));
        File.Move(temporary, _path, true);
    }

    public Abstractions.IAttachmentStore Attachments { get; }
    public WorkspaceData Data { get; }

    private static readonly JsonSerializerOptions _reader = new() { RespectNullableAnnotations = true };
    private readonly string _path;
}
