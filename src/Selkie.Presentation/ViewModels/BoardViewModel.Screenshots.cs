using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Manages local clipboard images independently of files supplied from outside Selkie.
/// </summary>
public sealed partial class BoardViewModel
{
    /// <summary>
    /// Attaches a PNG to the active editor without submitting it.
    /// </summary>
    /// <param name="png">
    /// Clipboard image encoded by the desktop adapter.
    /// </param>
    /// <param name="feedback">
    /// Whether the target is the reviewed task's follow-up message.
    /// </param>
    public void PasteScreenshot(byte[] png, bool feedback)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (feedback ? !CanContinue || Editing : !Editing || !Editor.EditingTask)
            throw new InvalidOperationException("Open a task editor or request changes first.");
        var files = feedback ? FeedbackFiles : Editor.Attachments;
        if (files.Count >= TaskAttachment.MAX_COUNT)
            throw new ArgumentException($"Attach up to {TaskAttachment.MAX_COUNT} files.");
        var id = Guid.NewGuid();
        var file = TaskAttachment.Create(ScreenshotPath(id), png);
        var folder = Directory.CreateDirectory(_library.ScreenshotFolder);
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The screenshot folder cannot be a link.");
        using (var stream = new FileStream(file.Path, FileMode.CreateNew, FileAccess.Write)) stream.Write(png);
        _library.Data.Screenshots.Add(id, file.Digest);
        files.Add(file);
        if (feedback) _library.Save();
        else SaveDraft(true);
    }

    [RelayCommand]
    private void RemoveFeedbackFile(TaskAttachment file)
    {
        FeedbackFiles.Remove(file);
        CollectScreenshots();
    }

    private string ScreenshotPath(Guid id) => Path.Combine(_library.ScreenshotFolder, $"Screenshot-{id:N}.png");

    private void CollectScreenshots()
    {
        if (_library.Data.Screenshots.Count == 0) return;
        try
        {
            if (Directory.Exists(_library.ScreenshotFolder) &&
                File.GetAttributes(_library.ScreenshotFolder).HasFlag(FileAttributes.ReparsePoint)) return;
            var keep = _board.Snapshot().SelectMany(t => t.Attachments.Concat(t.FollowUpFiles))
                .Concat(_library.Data.Drafts.Values.SelectMany(d => d.Files))
                .Concat(FeedbackFiles).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var changed = false;
            foreach (var (id, digest) in _library.Data.Screenshots.ToArray())
            {
                var path = ScreenshotPath(id);
                if (keep.Contains(path)) continue;
                if (File.Exists(path))
                {
                    var info = new FileInfo(path);
                    if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length > TaskAttachment.MAX_BYTES)
                        continue;
                    if (TaskAttachment.Create(path, File.ReadAllBytes(path)).Digest != digest) continue;
                    File.Delete(path);
                }
                changed |= _library.Data.Screenshots.Remove(id);
            }
            if (changed) _library.Save();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // A locked image can be collected during a later save or startup.
        }
    }

    public ObservableCollection<TaskAttachment> FeedbackFiles { get; } = [];
}
