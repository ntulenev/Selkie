using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Restores editor inputs and coordinates draft saves, template changes and stale completions.
/// </summary>
internal sealed class TaskDraftSession
{
    internal TaskDraftSession(IBoardQueries board, IWorkspaceLibrary library, Action collect)
    {
        _board = board;
        _library = library;
        _collect = collect;
    }

    internal BoardEditor Open(string mode, Project? project, WorkItem? selected, IReadOnlyList<AgentModel> models)
    {
        var editor = new BoardEditor(mode, project, selected, _library.Data);
        if (editor.EditingTask && project != null)
            editor.Candidates = _board.Tasks(project.Id).Where(t => mode != "Edit" || t.Id != selected?.Id)
                .Select(t => new Prerequisite(t,
                    mode == "Edit" && selected?.Dependencies.Contains(t.Id) == true)).ToArray();
        editor.Presets = _library.Data.Standards.Keys.Order().ToArray();
        editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
        Editor = editor;
        _draftKey = mode switch
        {
            "Edit" => $"task-{selected?.Id.Value}",
            "Duplicate" => $"copy-{selected?.Id.Value}",
            _ => $"new-{project?.Id.Value}"
        };
        if (Editor.EditingTask && _library.Data.Drafts.TryGetValue(_draftKey, out var saved))
        {
            Editor.Restore(saved, project, models);
            Editor.DraftStatus = "Draft restored";
        }
        Editor.Picker.Populate(models);
        _lastDraft = Editor.Snapshot();
        return editor;
    }

    internal void Discard()
    {
        _lastDraft = null;
        if (Editor.EditingTask && _library.Data.Drafts.Remove(_draftKey)) _library.Save();
        _collect();
    }

    internal bool Save(bool force = false)
    {
        try
        {
            var next = Editor.Snapshot();
            if (!force && _lastDraft != null && next.Files.SequenceEqual(_lastDraft.Files)
                && next.Dependencies!.SequenceEqual(_lastDraft.Dependencies!)
                && next with { Files = _lastDraft.Files, Dependencies = _lastDraft.Dependencies } == _lastDraft)
                return true;
            _library.Data.Drafts[_draftKey] = next;
            if (force)
            {
                _library.Save();
                _lastDraft = next;
                _collect();
                Editor.DraftStatus = "Draft saved";
            }
            else
            {
                _lastDraft = next;
                _ = AutosaveAsync(Editor, next);
            }
            return true;
        }
        catch (Exception error)
        {
            Editor.DraftStatus = "";
            Editor.Error = error.GetBaseException().Message;
            return false;
        }
    }

    private async Task AutosaveAsync(BoardEditor editor, TaskPreset snapshot)
    {
        try
        {
            editor.DraftStatus = "Saving…";
            await _library.SaveAsync();
            if (!ReferenceEquals(snapshot, _lastDraft) || !ReferenceEquals(Editor, editor)) return;
            _collect();
            editor.DraftStatus = "Draft saved";
        }
        catch (Exception error)
        {
            if (!ReferenceEquals(snapshot, _lastDraft) || !ReferenceEquals(Editor, editor)) return;
            _lastDraft = null;
            editor.DraftStatus = "";
            editor.Error = error.GetBaseException().Message;
        }
    }

    internal void SaveTemplate()
    {
        var name = Editor.TemplateName.Trim();
        if (string.IsNullOrEmpty(name) || !_library.Data.Templates.TryAdd(name, Editor.Snapshot(template: true)))
        {
            Editor.Error = "Enter a new template name.";
            return;
        }
        Editor.Error = "";
        _library.Save();
        Editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
        Editor.TemplateName = "";
    }

    internal void UseTemplate(string name, Project? project, IReadOnlyList<AgentModel> models) =>
        Editor.Restore(_library.Data.Templates[name] with { Files = Editor.Attachments.ToArray() }, project, models);

    internal void RemoveTemplate(string name)
    {
        _library.Data.Templates.Remove(name);
        _library.Save();
        Editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
    }

    private BoardEditor Editor { get; set; } = new("Add", null, null, new());
    private readonly IBoardQueries _board;
    private readonly IWorkspaceLibrary _library;
    private readonly Action _collect;
    private string _draftKey = "";
    private TaskPreset? _lastDraft;
}
