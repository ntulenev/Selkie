using Selkie.Models.Board;
using Selkie.Models.Ideas;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Remembers project selections without resuming execution or granting a previous session's permissions.
/// </summary>
public sealed partial class BoardViewModel
{
    /// <summary>
    /// Returns recently invoked palette actions in descending recency.
    /// </summary>
    public IEnumerable<PaletteCommand> RecentActions() => CommandHistory.Read(Workspace.RecentCommands);

    /// <summary>
    /// Records a built-in action without storing the search query or task content.
    /// </summary>
    /// <param name="command">
    /// Stable identifier of the action selected from the palette.
    /// </param>
    public void RememberCommand(PaletteCommand command)
    {
        CommandHistory.Record(Workspace.RecentCommands, command);
        _library.RequestSave();
    }

    private void Remember<T>(List<T> history, T value)
    {
        history.Remove(value);
        history.Insert(0, value);
        if (history.Count > WorkspaceData.HistoryCapacity) history.RemoveAt(history.Count - 1);
        _library.RequestSave();
    }

    /// <summary>
    /// Resolves recent task identifiers against the live board, skipping archived and deleted cards.
    /// </summary>
    public IEnumerable<TaskAlert> RecentCards()
    {
        var ids = Workspace.RecentTasks.ToHashSet();
        if (ids.Count == 0) yield break;
        var owners = Projects.ToDictionary(project => project.Id);
        var tasks = _board.Snapshot().Where(t => ids.Contains(t.Id.Value) && !IsArchived(t))
            .ToDictionary(t => t.Id.Value);
        foreach (var id in Workspace.RecentTasks)
            if (tasks.TryGetValue(id, out var item) && owners.TryGetValue(item.ProjectId, out var project))
                yield return new TaskAlert(project, item);
    }

    private void RestoreSelection()
    {
        _selection = null;
        if (Project == null) return;
        var id = Project.Id.Value;
        var recent = Workspace.RecentProjects;
        recent.Remove(id);
        recent.Insert(0, id);
        if (recent.Count > RecentLimit) recent.RemoveRange(RecentLimit, recent.Count - RecentLimit);
        if (Workspace.LastTasks.TryGetValue(id, out var saved))
            _selection = _board.Tasks(Project.Id).FirstOrDefault(t => t.Id.Value == saved && !IsArchived(t))?.Id;
    }

    /// <summary>
    /// Looks up saved ideas from the current project on the storage worker.
    /// </summary>
    /// <param name="text">
    /// Literal title or conversation fragment.
    /// </param>
    public async Task<IReadOnlyList<Idea>> SearchIdeasAsync(string text)
    {
        if (Project is not { } project) return [];
        return await _worker.RunAsync(() => _board.Ideas(project.Id).Where(i =>
            i.Draft.Title.Contains(text, StringComparison.OrdinalIgnoreCase) ||
            i.Draft.Messages.Any(m => m.Text.Contains(text, StringComparison.OrdinalIgnoreCase)))
            .Take(RecentLimit).ToArray());
    }

    /// <summary>
    /// Opens a saved conversation from the palette.
    /// </summary>
    /// <param name="idea">
    /// Previously matched discussion.
    /// </param>
    public void OpenIdea(Idea idea)
    {
        if (Project?.Id != idea.ProjectId) return;
        DiscussionRequested?.Invoke(new IdeaEditor(_board, _worker, _desktop, _catalog, _library, Project, _models, idea.Id));
    }

    public string Today
    {
        get
        {
            var today = DateTime.Today;
            var tasks = Projects.SelectMany(p => _board.Tasks(p.Id)).ToList();
            return $"Today   ·   {tasks.Count(t => t.CreatedAt.ToLocalTime().Date == today)} created     " +
                $"{tasks.Count(t => t.StartedAt?.ToLocalTime().Date == today)} started     " +
                $"{tasks.Count(t => t.CompletedAt?.ToLocalTime().Date == today && t.Stage == Stage.Done)} accepted";
        }
    }

    private const int RecentLimit = 12;
}
