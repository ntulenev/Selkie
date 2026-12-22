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
        if (feedback) CaptureFeedback(saveNow: true);
        else
        {
            Editor.QuickTask = false;
            _ = _drafts.SaveAsync(true);
        }
    }

    [RelayCommand]
    private void RemoveFeedbackFile(TaskAttachment file)
    {
        FeedbackFiles.Remove(file);
        CaptureFeedback(saveNow: false);
        CollectScreenshots();
        _ = _autosave.TickAsync();
    }

    private void DisplayFeedback(WorkItem? selected)
    {
        var saved = _reviews.For(selected?.Id);
        if (_feedbackTask != selected?.Id)
        {
            _feedbackTask = selected?.Id;
            ResetNotes();
            LoadFeedback(saved);
        }
        PreviousFeedback = saved != null && saved.Attempt != selected?.Attempt;
    }

    private void LoadFeedback(ReviewDraft? draft)
    {
        _loadingFeedback = true;
        try
        {
            Feedback = draft?.Text ?? "";
            FeedbackFiles.Clear();
            if (draft != null)
                foreach (var file in draft.Files) FeedbackFiles.Add(file);
        }
        finally { _loadingFeedback = false; }
    }

    partial void OnFeedbackChanged(string value) => CaptureFeedback(saveNow: false);

    private void CaptureFeedback(bool saveNow)
    {
        if (_loadingFeedback || Selected is not { Stage: Stage.Review } item || item.Id != _feedbackTask) return;
        _reviews.Update(item, Feedback, FeedbackFiles);
        PreviousFeedback = false;
        if (saveNow) _ = _autosave.TickAsync();
    }

    [RelayCommand]
    private void DiscardFeedback()
    {
        LoadFeedback(null);
        CaptureFeedback(saveNow: false);
        CollectScreenshots();
        _ = _autosave.TickAsync();
    }

    private void CollectScreenshots()
    {
        if (_library.Data.Screenshots.Count == 0) return;
        var keep = CurrentFiles();
        if (_library.Data.Screenshots.Keys.All(id => keep.Contains(_library.Attachments.PathFor(id)))) return;
        _collectRequested = true;
        _autosave.Request();
    }

    private async Task PersistDraftsAsync()
    {
        if (!_collectRequested)
        {
            await _library.SaveAsync();
            return;
        }

        _collectRequested = false;
        try
        {
            var registered = _library.Data.Screenshots;
            var keep = CurrentFiles();
            var pending = registered.Keys.Where(id => !keep.Contains(_library.Attachments.PathFor(id))).ToArray();
            // The previous workspace must remain usable for recovery until its replacement is on disk.
            await _library.SaveAsync();
            if (pending.Length == 0 || _collectRequested) return;
            var discussions = await _worker.RunAsync(() => AttachmentReferences.IdeaFiles(
                _board.Projects().SelectMany(project => _board.Ideas(project.Id))).ToArray());
            if (_collectRequested) return;
            keep = CurrentFiles();
            keep.UnionWith(discussions.Select(file => file.Path));
            var changed = false;
            foreach (var id in pending)
            {
                if (keep.Contains(_library.Attachments.PathFor(id)) || !registered.TryGetValue(id, out var digest))
                    continue;
                if (_library.Attachments.TryRemove(id, digest)) changed |= registered.Remove(id);
            }
            if (changed) await _library.SaveAsync();
        }
        catch
        {
            _collectRequested = true;
            throw;
        }
    }

    private HashSet<string> CurrentFiles()
    {
        var keep = AttachmentReferences.Paths(_library.Data, _board.Snapshot(), []);
        keep.UnionWith(FeedbackFiles.Select(file => file.Path));
        if (Editing && Editor.EditingTask) keep.UnionWith(Editor.Attachments.Select(file => file.Path));
        return keep;
    }

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] public partial bool PreviousFeedback { get; set; }
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    [CommunityToolkit.Mvvm.ComponentModel.NotifyPropertyChangedFor(nameof(DraftSaveFailed))]
    public partial string DraftSaveError { get; set; } = "";
    public bool DraftSaveFailed => DraftSaveError.Length != 0;

    public ObservableCollection<TaskAttachment> FeedbackFiles { get; } = [];

    private bool _collectRequested;
    private bool _loadingFeedback;
}
