using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Edits one design decision while retaining its original date and optional retirement date.
/// </summary>
public sealed partial class DecisionDraft : ObservableObject
{
    internal DecisionDraft(ArchitectureDecision decision)
    {
        Title = decision.Title;
        Reason = decision.Reason;
        Recorded = decision.Recorded;
        Retired = decision.Retired;
    }

    internal ArchitectureDecision Snapshot() => new()
    {
        Title = Title.Trim(), Reason = Reason.Trim(), Recorded = Recorded, Retired = Retired
    };

    [RelayCommand]
    private void Toggle()
    {
        Retired = Retired == null ? DateTimeOffset.UtcNow : null;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(Action));
    }

    public string State => Retired is { } date ? $"Retired  ·  {date.ToLocalTime():dd MMM yyyy}" : "Active";
    public string Action => Retired == null ? "Retire" : "Restore";
    public string Date => Recorded.ToLocalTime().ToString("dd MMM yyyy");
    public DateTimeOffset Recorded { get; }
    public DateTimeOffset? Retired { get; private set; }
    [ObservableProperty] public partial string Title { get; set; }
    [ObservableProperty] public partial string Reason { get; set; }
}
