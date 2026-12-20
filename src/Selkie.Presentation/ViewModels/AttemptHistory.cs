using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Read-only per-attempt inspection, independent of the current review and live conversation.
/// </summary>
public sealed partial class AttemptHistory : ObservableObject
{
    internal void Clear()
    {
        Selected = null;
        Attempts.Clear();
    }

    internal void Append(Entry entry)
    {
        if (entry.Attempt == 0) return;
        if (Attempts.Count == 0 || Attempts[0].Number != entry.Attempt)
        {
            var follow = Selected == null || Selected == Attempts.FirstOrDefault();
            Attempts.Insert(0, new AttemptSummary(entry.Attempt, entry.At));
            if (follow) Selected = Attempts[0];
        }
        Attempts[0].Append(entry);
    }

    public ObservableCollection<AttemptSummary> Attempts { get; } = [];
    [ObservableProperty] public partial AttemptSummary? Selected { get; set; }
}
