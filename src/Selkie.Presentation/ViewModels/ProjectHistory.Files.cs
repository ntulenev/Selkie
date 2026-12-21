using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Abstractions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Navigates bounded pages of changed paths for the selected commit.
/// </summary>
public sealed partial class ProjectHistory
{
    partial void OnSelectedChanged(CommitRow? value)
    {
        _listing?.Cancel();
        ResetFiles();
        if (value != null && !_closed) _ = ListAsync(value.Commit, 0);
    }

    private void ResetFiles()
    {
        File = null;
        Files = [];
        Patch = "";
        Detail = "";
        ShowFilePaging = false;
        HasPreviousFiles = false;
        HasNextFiles = false;
    }

    [RelayCommand]
    private Task PreviousFiles() => GoToFilesAsync(_offset - GitChangePage.SIZE);

    [RelayCommand]
    private Task NextFiles() => GoToFilesAsync(_offset + GitChangePage.SIZE);

    [RelayCommand]
    private Task LastFiles() => GoToFilesAsync((_total - 1) / GitChangePage.SIZE * GitChangePage.SIZE);

    private Task GoToFilesAsync(int offset) =>
        !_closed && Selected != null && offset >= 0 && offset < _total
            ? ListAsync(Selected.Commit, offset) : Task.CompletedTask;

    private async Task ListAsync(GitCommit commit, int offset)
    {
        _listing?.Cancel();
        using var request = new CancellationTokenSource();
        _listing = request;
        ResetFiles();
        Detail = "Reading changes…";
        try
        {
            var page = await Task.Run(() => _git.FilesAsync(_project.Path, commit, request.Token, offset));
            if (request.IsCancellationRequested) return;
            _offset = offset;
            _total = page.Total;
            Files = page.Files;
            ShowFilePaging = _total > GitChangePage.SIZE;
            HasPreviousFiles = offset > 0;
            HasNextFiles = offset + Files.Length < _total;
            Detail = _total == 0 ? "No file changes" : _total <= GitChangePage.SIZE ?
                $"Changed files  ·  {_total}" : $"Files {offset + 1}–{offset + Files.Length} of {_total}";
            File = Files.FirstOrDefault();
        }
        catch (Exception error) { if (!request.IsCancellationRequested) Detail = error.Message; }
        finally { if (ReferenceEquals(_listing, request)) _listing = null; }
    }

    [ObservableProperty] public partial bool ShowFilePaging { get; set; }
    [ObservableProperty] public partial bool HasPreviousFiles { get; set; }
    [ObservableProperty] public partial bool HasNextFiles { get; set; }
    private int _offset;
    private int _total;
}
