using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Selectable dependency for the current editor draft.
/// </summary>
/// <param name="item">
/// Candidate task from this project.
/// </param>
/// <param name="required">
/// Whether it is already a prerequisite.
/// </param>
public sealed partial class Prerequisite(WorkItem item, bool required) : ObservableObject
{
    public WorkItem Item { get; } = item;
    [ObservableProperty] public partial bool Required { get; set; } = required;
}
