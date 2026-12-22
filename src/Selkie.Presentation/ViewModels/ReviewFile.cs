using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Abstractions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// A single selectable entry in the Git file list.
/// </summary>
/// <param name="file">
/// File as inspected by Git.
/// </param>
public sealed partial class ReviewFile(GitFile file) : ObservableObject
{
    public GitFile File { get; } = file;
    public string Scope => File.PartiallyStaged ? "Partially staged" : File.Pending ? "Pending" : "Committed";
    [ObservableProperty] public partial bool Included { get; set; }
}
