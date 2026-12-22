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

    internal BoardEditor Open(EditorMode mode, Project? project, WorkItem? selected, IReadOnlyList<AgentModel> models)
    {
        var quick = mode == EditorMode.Quick;
        if (quick) mode = EditorMode.New;
        var editor = new BoardEditor(mode, project, selected, _library.Data);
        if (editor.EditingTask && project != null)
            editor.Candidates = _board.Tasks(project.Id).Where(t => mode != EditorMode.Edit || t.Id != selected?.Id)
                .Select(t => new Prerequisite(t,
                    mode == EditorMode.Edit && selected?.Dependencies.Contains(t.Id) == true)).ToArray();
        editor.Presets = _library.Data.Standards.Keys.Order().ToArray();
        editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
        Editor = editor;
        _draftKey = mode switch
        {
            EditorMode.Edit => $"task-{selected?.Id.Value}",
            EditorMode.Duplicate => $"copy-{selected?.Id.Value}",
            _ => $"new-{project?.Id.Value}"
        };
        if (Editor.EditingTask && _library.Data.Drafts.TryGetValue(_draftKey, out var saved))
        {
            Editor.RestoreDraft(saved, project, models);
            Editor.DraftStatus = "Draft restored";
        }
        else if (quick) Editor.QuickTask = true;
        Editor.Picker.Populate(models);
        _lastDraft = Editor.Snapshot();
        return editor;
    }

    internal async Task DiscardConfirmedAsync()
    {
        _lastDraft = null;
        if (!_library.Data.Drafts.Remove(_draftKey, out var saved)) return;
        try { await _library.SaveAsync(); }
        catch
        {
            _library.Data.Drafts[_draftKey] = saved;
            throw;
        }
    }

    internal void Discard()
    {
        _lastDraft = null;
        if (Editor.EditingTask && _library.Data.Drafts.Remove(_draftKey)) _library.RequestSave();
        _collect();
    }

    internal async Task<bool> SaveAsync(bool force = false)
    {
        var editor = Editor;
        TaskPreset? next = null;
        try
        {
            next = editor.Snapshot();
            if (!force && _lastDraft != null && SameDraft(next, _lastDraft)) return true;
            _library.Data.Drafts[_draftKey] = next;
            _lastDraft = next;
            editor.DraftStatus = "Saving…";
            await _library.SaveAsync();
            if (!ReferenceEquals(next, _lastDraft) || editor != Editor) return false;
            if (!SameDraft(editor.Snapshot(), next))
            {
                editor.DraftStatus = "Unsaved changes";
                return false;
            }
            _collect();
            editor.DraftStatus = "Draft saved";
            return true;
        }
        catch (Exception error)
        {
            if (editor != Editor || next != null && !ReferenceEquals(next, _lastDraft)) return false;
            _lastDraft = null;
            editor.DraftStatus = "";
            editor.Error = error.GetBaseException().Message;
            return false;
        }
    }

    private static bool SameDraft(TaskPreset current, TaskPreset saved) =>
        current.Files.SequenceEqual(saved.Files) && current.Dependencies!.SequenceEqual(saved.Dependencies!)
        && current with { Files = saved.Files, Dependencies = saved.Dependencies } == saved;

    internal void SaveTemplate()
    {
        var name = Editor.TemplateName.Trim();
        if (string.IsNullOrEmpty(name) || !_library.Data.Templates.TryAdd(name, Editor.Snapshot(template: true)))
        {
            Editor.Error = "Enter a new template name.";
            return;
        }
        Editor.Error = "";
        _library.RequestSave();
        Editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
        Editor.TemplateName = "";
    }

    internal void UseTemplate(string name, Project? project, IReadOnlyList<AgentModel> models) =>
        Editor.Restore(_library.Data.Templates[name] with { Files = Editor.Attachments.ToArray() }, project, models);

    internal void RemoveTemplate(string name)
    {
        _library.Data.Templates.Remove(name);
        _library.RequestSave();
        Editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
    }

    internal async Task SaveStandardsAsync()
    {
        try
        {
            var name = Editor.PresetName.Trim();
            var standards = _library.Data.Standards;
            if (name.Length == 0 || !standards.TryAdd(name, Editor.Standards()))
                throw new ArgumentException("Choose a new name for these standards.");
            try { await _library.SaveAsync(); }
            catch { standards.Remove(name); throw; }
            Editor.Presets = standards.Keys.Order().ToArray();
            Editor.PresetName = "";
            Editor.Error = "";
        }
        catch (Exception error) { Editor.Error = error.Message; }
    }

    internal void UseStandards(string name)
    {
        if (_library.Data.Standards.TryGetValue(name, out var standards)) Editor.ApplyStandards(standards);
    }

    internal Task SaveDefaultsAsync() =>
        _library.SaveDefaultsAsync(new WorkspaceData
        {
            DefaultModel = Editor.Picker.Model.Value, DefaultEffort = Editor.Picker.Effort.Value,
            LargeText = Editor.LargeText, Notifications = Editor.Notifications,
            MinimizeToTray = Editor.MinimizeToTray, Chime = Editor.Chime,
            AutomaticUpdates = Editor.AutomaticUpdates
        });

    private BoardEditor Editor { get; set; } = new(EditorMode.Add, null, null, new());
    private readonly IBoardQueries _board;
    private readonly IWorkspaceLibrary _library;
    private readonly Action _collect;
    private string _draftKey = "";
    private TaskPreset? _lastDraft;
}
