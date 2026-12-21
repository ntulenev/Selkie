using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Owns feedback snapshots across selection changes and coalesces typing until the next board tick.
/// </summary>
/// <param name="library">
/// Workspace shared with backup and attachment collection.
/// </param>
internal sealed class ReviewDraftSession(IWorkspaceLibrary library)
{
    internal ReviewDraft? For(WorkItemId? id) =>
        id == null ? null : library.Data.ReviewDrafts.GetValueOrDefault(id.Value);

    internal void Update(WorkItem item, string text, IEnumerable<TaskAttachment> images)
    {
        var next = new ReviewDraft(item.Attempt, text, [.. images]);
        if (next.Text.Length == 0 && next.Files.IsEmpty) library.Data.ReviewDrafts.Remove(item.Id.Value);
        else library.Data.ReviewDrafts[item.Id.Value] = next;
        _dirty = true;
    }

    internal void SavePending()
    {
        if (!_dirty) return;
        _dirty = false;
        library.RequestSave();
    }

    internal bool Submitted(WorkItemId id, string text, IReadOnlyList<TaskAttachment> files)
    {
        var draft = For(id);
        if (draft != null && (draft.Text != text || !draft.Files.SequenceEqual(files))) return false;
        if (library.Data.ReviewDrafts.Remove(id.Value)) library.RequestSave();
        return true;
    }

    internal void Reconcile(IEnumerable<WorkItem> cards)
    {
        var ids = cards.Select(card => card.Id.Value).ToHashSet();
        var data = library.Data;
        var changed = data.Archived.RemoveWhere(id => !ids.Contains(id.Value)) > 0;
        changed |= data.ReviewNotes.RemoveAll(note => !ids.Contains(note.TaskId.Value)) > 0;
        foreach (var id in data.ReviewDrafts.Keys.Where(id => !ids.Contains(id)).ToArray())
            changed |= data.ReviewDrafts.Remove(id);
        foreach (var (project, id) in data.LastTasks.ToArray())
            if (!ids.Contains(id)) changed |= data.LastTasks.Remove(project);
        foreach (var key in data.Drafts.Keys.ToArray())
        {
            if (!key.StartsWith("task-", StringComparison.Ordinal) &&
                !key.StartsWith("copy-", StringComparison.Ordinal)) continue;
            if (Guid.TryParse(key.AsSpan(key.IndexOf('-') + 1), out var id) && !ids.Contains(id))
                changed |= data.Drafts.Remove(key);
        }
        if (changed) library.RequestSave();
    }

    private bool _dirty;
}
