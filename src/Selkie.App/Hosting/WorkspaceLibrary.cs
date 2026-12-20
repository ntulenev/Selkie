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
        Data = new WorkspaceData();
        if (!File.Exists(_path)) return;
        try
        {
            var data = JsonSerializer.Deserialize<WorkspaceData>(File.ReadAllText(_path));
            if (data?.Drafts == null || data.Templates == null || data.Archived == null ||
                data.Agents == null || data.Screenshots == null || data.ReviewNotes == null)
                throw new JsonException("Invalid workspace state.");
            if (data.Standards == null || data.Standards.Values.Any(s => s == null))
                throw new JsonException("Invalid development standards.");
            foreach (var standard in data.Standards.Values) standard.Validate();
            data.Agents.Validate();
            if (data.VisualWorkflows == null || data.VisualWorkflows.Any(w => w?.Graph == null))
                throw new JsonException("Invalid graph library.");
            foreach (var graph in data.VisualWorkflows) graph.Validate();
            foreach (var preset in data.Drafts.Values.Concat(data.Templates.Values))
            {
                if (preset == null) throw new JsonException("Invalid task preset.");
                preset.Workflow?.Validate();
            }
            Data = data;
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            File.Move(_path, $"{_path}.{Guid.NewGuid():N}.invalid");
        }
    }

    /// <inheritdoc/>
    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Data));
        File.Move(temporary, _path, true);
    }

    public string ScreenshotFolder => Path.ChangeExtension(_path, "screenshots");
    public WorkspaceData Data { get; }

    private readonly string _path;
}
