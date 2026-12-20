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
    public WorkspaceLibrary(IOptions<StorageOptions> storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        _path = Path.ChangeExtension(storage.Value.FilePath, ".workspace.json");
        Data = File.Exists(_path)
            ? JsonSerializer.Deserialize<WorkspaceData>(File.ReadAllText(_path)) ?? new()
            : new();
    }

    /// <inheritdoc/>
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Data));
        File.Move(temporary, _path, true);
    }

    public WorkspaceData Data { get; }

    private readonly string _path;
}
