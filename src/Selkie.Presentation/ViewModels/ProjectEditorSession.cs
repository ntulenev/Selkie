using Selkie.Models.Ideas;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Saves a project from a captured editor and creates its initial discussion when requested.
/// </summary>
/// <param name="board">
/// Project operations.
/// </param>
/// <param name="worker">
/// Storage worker.
/// </param>
/// <param name="library">
/// Local selection preferences.
/// </param>
/// <param name="discussion">
/// Opens a project discussion using the current model catalog.
/// </param>
internal sealed class ProjectEditorSession(IProjectCommands board, IBoardWorker worker, IWorkspaceLibrary library,
    Func<Project, IdeaId?, IdeaEditor> discussion)
{
    internal async Task<(Project Project, IdeaEditor? Discussion)> SaveAsync(BoardEditor editor)
    {
        var project = editor.ProjectDraft();
        var original = editor.OriginalProject;
        if (!editor.Creating)
        {
            await worker.RunAsync(() =>
            {
                board.Save(project, original);
                return true;
            });
            return (board.Projects().Single(p => p.Id == project.Id), null);
        }

        var draft = editor.FromIdea ? discussion(project, null).FirstDraft(project.Name, editor.IdeaText) : null;
        editor.DraftStatus = "Initializing Git…";
        try
        {
            await Task.Run(() => board.CreateProjectAsync(project, draft, CancellationToken.None));
            return (board.Projects().Single(p => p.Id == project.Id), draft == null ? null : discussion(project, draft.Id));
        }
        finally { editor.DraftStatus = ""; }
    }

    internal void Remember(Project? project)
    {
        if (library.Data.LastProject == project?.Id) return;
        library.Data.LastProject = project?.Id;
        library.RequestSave();
    }
}
