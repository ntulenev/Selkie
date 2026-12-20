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
        var file = _library.Attachments.Create(id, png);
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

    private void CollectScreenshots()
    {
        var registered = _library.Data.Screenshots;
        if (registered.Count == 0) return;
        var keep = AttachmentReferences.Paths(_library.Data, _board.Snapshot(), []);
        keep.UnionWith(FeedbackFiles.Select(file => file.Path));
        var pending = registered.Keys.Where(id => !keep.Contains(_library.Attachments.PathFor(id))).ToArray();
        if (pending.Length == 0) return;
        var ideas = _board.Projects().SelectMany(project => _board.Ideas(project.Id));
        keep.UnionWith(AttachmentReferences.IdeaFiles(ideas).Select(file => file.Path));
        var changed = false;
        foreach (var id in pending)
        {
            if (keep.Contains(_library.Attachments.PathFor(id))) continue;
            if (_library.Attachments.TryRemove(id, registered[id])) changed |= registered.Remove(id);
        }
        if (changed) Guard(_library.Save);
    }

    public ObservableCollection<TaskAttachment> FeedbackFiles { get; } = [];
}
