using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Separates an editable memory summary from the original accepted task result.
/// </summary>
public sealed partial class OutcomeDraft : ObservableObject
{
    internal OutcomeDraft(WorkItem task)
    {
        Task = task;
        _automatic = TaskSummary.Automatic(task);
        Text = string.IsNullOrEmpty(task.SummaryOverride) ? _automatic : task.SummaryOverride;
        Excluded = task.SummaryOverride == "";
    }

    [RelayCommand]
    private void Automatic()
    {
        Text = _automatic;
        Excluded = false;
    }

    internal string? Snapshot()
    {
        if (Excluded) return "";
        if (string.IsNullOrWhiteSpace(Text))
            throw new ArgumentException($"Write a summary or exclude “{Task.Title}” from memory.");
        return Text.Trim() == _automatic ? null : Text.Trim();
    }

    partial void OnTextChanged(string value) => OnPropertyChanged(nameof(State));
    partial void OnExcludedChanged(bool value) => OnPropertyChanged(nameof(State));

    public string State => Excluded ? "Excluded" : Text == _automatic ? "Automatic" : "Edited";
    public string Date => Task.CompletedAt?.ToLocalTime().ToString("dd MMM yyyy") ?? "Accepted";
    public WorkItem Task { get; }
    [ObservableProperty] public partial string Text { get; set; }
    [ObservableProperty] public partial bool Excluded { get; set; }
    private readonly string _automatic;
}
