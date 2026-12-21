using CommunityToolkit.Mvvm.Input;
using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Binds mutations to the selected task captured before dispatching a command.
/// </summary>
internal sealed partial class TaskCommands
{
    internal TaskCommands(ITaskCommands board, IDesktopActions desktop, IWorkspaceLibrary library, ITaskInteraction view)
    {
        _board = board;
        _desktop = desktop;
        _library = library;
        _view = view;
    }

    private Task ChangeSelectedAsync(Action<WorkItem> change) =>
        _view.Selected is { } item ? _view.ChangeAsync(() => change(item)) : Task.CompletedTask;

    [RelayCommand]
    private Task Up() => ChangeSelectedAsync(item => _board.Move(item.Id, true));

    [RelayCommand]
    private Task Down() => ChangeSelectedAsync(item => _board.Move(item.Id, false));

    [RelayCommand]
    private Task Run() => ChangeSelectedAsync(item => _board.Start(item.Id));

    [RelayCommand]
    private Task Fresh() => ChangeSelectedAsync(item => _board.Start(item.Id, fresh: true));

    [RelayCommand]
    private Task Stop() => ChangeSelectedAsync(item => _board.Stop(item.Id));

    [RelayCommand]
    private Task Send()
    {
        var answer = _view.Answer;
        return ChangeSelectedAsync(item => _board.Respond(item, HumanReply.Answer(answer)));
    }

    [RelayCommand]
    private Task Approve() => ChangeSelectedAsync(item => _board.Respond(item, HumanReply.Decide(true)));

    [RelayCommand]
    private Task Decline() => ChangeSelectedAsync(item => _board.Respond(item, HumanReply.Decide(false)));

    [RelayCommand]
    private Task Reopen()
    {
        if (_view.Selected is not { } item) return Task.CompletedTask;
        return _view.ChangeAsync(() => _board.Reopen(item.Id), () =>
        {
            if (_library.Data.Archived.Remove(item.Id)) _library.RequestSave();
        });
    }

    [RelayCommand]
    private Task RequestChanges()
    {
        if (_view.Selected is not { } item) return Task.CompletedTask;
        var feedback = _view.Feedback;
        var files = _view.Files.ToArray();
        return _view.ChangeAsync(() => _board.RequestChanges(item, feedback, files), _view.FeedbackSent);
    }

    [RelayCommand]
    private Task Done() => ChangeSelectedAsync(item => _board.Accept(item.Id));

    [RelayCommand]
    private Task Delete()
    {
        if (_view.Selected is not { } item || !_desktop.ConfirmDeletion(item.Title)) return Task.CompletedTask;
        return _view.ChangeAsync(() => _board.Delete(item.Id), () =>
        {
            if (_library.Data.ReviewNotes.RemoveAll(n => n.TaskId == item.Id) > 0) _library.RequestSave();
            _view.Deleted();
        });
    }

    private readonly ITaskCommands _board;
    private readonly IDesktopActions _desktop;
    private readonly IWorkspaceLibrary _library;
    private readonly ITaskInteraction _view;
}
