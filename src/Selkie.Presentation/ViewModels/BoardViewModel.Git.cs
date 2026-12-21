using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Abstractions;
using Selkie.Models.Projects;
using CommunityToolkit.Mvvm.Input;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Presents the inspected file list and selected patch without changing the Git index.
/// </summary>
public sealed partial class BoardViewModel
{
    /// <summary>
    /// Requests a release preview or confirms the displayed local tag.
    /// </summary>
    /// <param name="project">
    /// Registered project snapshot.
    /// </param>
    /// <param name="bump">
    /// Requested increment.
    /// </param>
    /// <param name="confirmed">
    /// Previous preview, or null to inspect.
    /// </param>
    /// <param name="token">
    /// Dialog lifetime.
    /// </param>
    public Task<ReleasePlan> ReleaseAsync(Project project, ReleaseBump bump, ReleasePlan? confirmed,
        CancellationToken token) => _board.ReleaseAsync(project.Id, bump, confirmed, token);

    partial void OnChangesChanged(GitReview? value)
    {
        var previous = CurrentFile?.File;
        var included = Files.Where(f => f.Included).Select(f => f.File).ToHashSet();
        Files = value?.Files.Select(file => new ReviewFile(file)
            { Included = included.Contains(file) }).ToArray() ?? [];
        CurrentFile = Files.FirstOrDefault(f => f.File == previous) ??
            Files.FirstOrDefault(f => f.File.Path == previous?.Path) ?? Files.FirstOrDefault();
        OnPropertyChanged(nameof(HasChanges));
    }

    partial void OnCurrentFileChanged(ReviewFile? value)
    {
        Lines = value == null ? [] : DiffRow.Parse(value.File.Patch);
        SelectedLine = null;
        OnPropertyChanged(nameof(Unified));
    }

    /// <summary>
    /// Returns literal names explicitly checked by the reviewer.
    /// </summary>
    public string[] SelectedPaths() =>
        Files.Where(f => f.File.Pending && f.Included).Select(f => f.File.Path).ToArray();

    partial void OnSelectedLineChanged(DiffRow? value)
    {
        NoteSide = value?.Right == null ? "Before" : "After";
    }

    [RelayCommand]
    private void AddNote() => Guard(() =>
    {
        if (Selected == null || Changes == null || CurrentFile == null || SelectedLine == null)
            throw new InvalidOperationException("Select a line in the diff.");
        var before = NoteSide == "Before";
        var line = before ? SelectedLine.Left : SelectedLine.Right;
        if (line == null) throw new InvalidOperationException("Select a numbered line on this side.");
        ArgumentException.ThrowIfNullOrWhiteSpace(NoteText);
        var note = new ReviewNote(Selected.Id, CurrentFile.File.Path, Changes.Commit, NoteSide, line.Value,
            before ? SelectedLine.Before : SelectedLine.After, NoteText.Trim());
        Workspace.ReviewNotes.Add(note);
        _library.RequestSave();
        NoteText = "";
        OnPropertyChanged(nameof(Notes));
    });

    [RelayCommand]
    private void RemoveNote(ReviewNote note) => Guard(() =>
    {
        Workspace.ReviewNotes.Remove(note);
        _library.RequestSave();
        OnPropertyChanged(nameof(Notes));
    });

    internal void ResetNotes()
    {
        NoteText = "";
        OnPropertyChanged(nameof(Notes));
    }

    public ReviewNote[] Notes => Workspace.ReviewNotes.Where(n => n.TaskId == Selected?.Id).ToArray();
    public Choice[] Sides { get; } = [new("After", "After"), new("Before", "Before")];
    [ObservableProperty] public partial string NoteSide { get; set; } = "After";
    [ObservableProperty] public partial string NoteText { get; set; } = "";
    [ObservableProperty] public partial ReviewFile[] Files { get; set; } = [];
    [ObservableProperty] public partial ReviewFile? CurrentFile { get; set; }
    [ObservableProperty] public partial IReadOnlyList<DiffRow> Lines { get; set; } = [];
    [ObservableProperty] public partial DiffRow? SelectedLine { get; set; }
    public string Unified => CurrentFile?.File.Patch ?? "";
    public bool HasChanges => Changes is { Removed: false };
    private const int SHORT_SHA = 8;
}
