using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Abstractions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Loads cross-project task and log matches independently of board selection and editor state.
/// </summary>
public sealed partial class BoardSearch : ObservableObject
{
    internal BoardSearch(IBoardQueries board, IBoardWorker worker, IDesktopActions desktop)
    {
        _board = board;
        _worker = worker;
        _desktop = desktop;
    }

    [RelayCommand]
    private async Task Find()
    {
        var query = Query;
        try
        {
            Matches = [];
            SearchStatus = "Searching…";
            var found = string.IsNullOrWhiteSpace(query) ? [] : await _worker.RunAsync(() => _board.Search(query));
            if (Query != query)
            {
                SearchStatus = "";
                return;
            }
            var projects = _board.Projects().ToDictionary(p => p.Id);
            Matches = found.Select(t => new TaskAlert(projects[t.ProjectId], t)).ToArray();
            SearchStatus = string.IsNullOrWhiteSpace(query) ? "" : $"{Matches.Length} matches";
        }
        catch (Exception error)
        {
            SearchStatus = "";
            _desktop.ReportError(error.GetBaseException().Message);
        }
    }

    internal void Clear()
    {
        Matches = [];
        SearchStatus = "";
    }

    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial string SearchStatus { get; set; } = "";
    [ObservableProperty] public partial TaskAlert[] Matches { get; set; } = [];

    private readonly IBoardQueries _board;
    private readonly IBoardWorker _worker;
    private readonly IDesktopActions _desktop;
}
