using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Abstractions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Presents the inspected file list and selected patch without changing the Git index.
/// </summary>
public sealed partial class BoardViewModel
{
    partial void OnChangesChanged(GitReview? value)
    {
        var path = CurrentFile?.File.Path;
        Files = value?.Files.Select(file => new ReviewFile(file)).ToArray() ?? [];
        CurrentFile = Files.FirstOrDefault(f => f.File.Path == path) ?? Files.FirstOrDefault();
        OnPropertyChanged(nameof(HasChanges));
    }

    partial void OnCurrentFileChanged(ReviewFile? value)
    {
        Lines = value == null ? [] : DiffRow.Parse(value.File.Patch);
        SelectedLine = null;
    }

    /// <summary>
    /// Returns literal names explicitly checked by the reviewer.
    /// </summary>
    public string[] SelectedPaths() => Files.Where(f => f.File.Pending && f.Included).Select(f => f.File.Path).ToArray();

    [ObservableProperty] public partial ReviewFile[] Files { get; set; } = [];
    [ObservableProperty] public partial ReviewFile? CurrentFile { get; set; }
    [ObservableProperty] public partial IReadOnlyList<DiffRow> Lines { get; set; } = [];
    [ObservableProperty] public partial DiffRow? SelectedLine { get; set; }
    public bool HasChanges => Changes != null;
    private const int SHORT_SHA = 8;
}
