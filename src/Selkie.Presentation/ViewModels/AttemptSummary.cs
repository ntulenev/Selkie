using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Groups the timeline, conversation and raw log by execution number.
/// </summary>
/// <param name="number">
/// One-based execution number.
/// </param>
/// <param name="started">
/// First recorded event time in UTC.
/// </param>
public sealed partial class AttemptSummary(int number, DateTime started) : ObservableObject
{
    internal void Append(Entry entry)
    {
        if (_end == null && entry.Source == "Board" && entry.Text is not ("Started" or "Task updated")
            && !entry.Text.StartsWith("Thread ", StringComparison.Ordinal)
            && !entry.Text.StartsWith("Worktree ", StringComparison.Ordinal))
            _end = entry.At;
        var elapsed = (_end ?? entry.At) - started;
        Duration = $"{started:dd MMM yyyy · HH:mm:ss} UTC    /    " +
            $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        if (entry.Context is { Total: not null } checkpoint)
        {
            var id = checkpoint.ThreadId;
            if (Checkpoints.TryGetValue(id, out var first))
                checkpoint = checkpoint with { Resumed = first.Resumed };
            Checkpoints[id] = checkpoint;
        }
        Log.Add(entry);
        if (entry.Source is "Text" or "Output") return;
        Timeline.Add(entry);
        if (entry.Source is "Agent" or "Request" or "You" or "Follow-up" or "Reviewer" or "Workflow")
            Messages.Add(entry);
    }

    internal Dictionary<string, EventContext> Checkpoints { get; } = [];
    internal TokenCounts? Counts { get; set; }
    [ObservableProperty] public partial string Usage { get; set; } = UsageViewModel.UNAVAILABLE;
    public int Number { get; } = number;
    public string Label => $"Attempt {Number}";
    public ObservableCollection<Entry> Timeline { get; } = [];
    public ObservableCollection<Entry> Messages { get; } = [];
    public ObservableCollection<Entry> Log { get; } = [];
    [ObservableProperty] public partial string Duration { get; set; } = "";
    private DateTime? _end;
}
