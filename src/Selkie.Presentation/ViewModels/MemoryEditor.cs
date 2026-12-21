using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Keeps editable project guidance isolated until the user saves the complete draft.
/// </summary>
public sealed partial class MemoryEditor : ObservableObject
{
    internal MemoryEditor(IBoard board, IBoardWorker worker, Project project, string goal)
    {
        _board = board;
        _worker = worker;
        _project = project;
        Goal = goal;
        var policy = project.Policy;
        Stack = policy.Standards.Stack;
        Guidelines = policy.Standards.Guidelines;
        Notes = policy.Memory;
        Architecture = policy.Knowledge.Architecture;
        ShareSummaries = policy.Knowledge.ShareSummaries;
        Decisions = new(policy.Knowledge.Decisions.Select(d => new DecisionDraft(d)));
        Outcomes = board.Tasks(project.Id).Where(t => t.Stage == Stage.Done).OrderByDescending(t => t.CompletedAt)
            .Select(t => new OutcomeDraft(t)).ToArray();
        Selected = Outcomes.FirstOrDefault();
    }

    [RelayCommand]
    private void AddDecision()
    {
        var row = new DecisionDraft(new ArchitectureDecision { Title = "", Reason = "" });
        Decisions.Insert(0, row);
        Status = "";
    }

    [RelayCommand]
    private void RemoveDecision(DecisionDraft decision) => Decisions.Remove(decision);

    private MemoryChange Snapshot()
    {
        var changes = new Dictionary<WorkItem, string?>();
        foreach (var row in Outcomes)
        {
            var text = row.Snapshot();
            if (row.Task.SummaryOverride != text) changes.Add(row.Task, text);
        }
        var decisions = Decisions.Select(d => d.Snapshot()).ToArray();
        if (decisions.Any(d => d.Title.Length == 0 || d.Reason.Length == 0))
            throw new ArgumentException("Fill in the title and reason for each decision, or remove the empty entry.");
        return new MemoryChange
        {
            Original = _project, Stack = Stack.Trim(), Guidelines = Guidelines.Trim(), Notes = Notes.Trim(),
            Knowledge = new ProjectMemory
            {
                Architecture = Architecture.Trim(), ShareSummaries = ShareSummaries, Decisions = [.. decisions]
            },
            Summaries = changes
        };
    }

    private static string MissingReferences(MemoryChange change)
    {
        const int maxReferences = 100;
        const int maxWarnings = 4;
        var notes = string.Join("\n", change.Knowledge.Decisions.Where(d => d.Retired == null)
            .Select(d => d.Reason).Append(change.Knowledge.Architecture).Append(change.Notes));
        var paths = System.Text.RegularExpressions.Regex.Matches(notes,
                @"`([a-zA-Z0-9_./-]+\.(?:cs|csproj|slnx|xaml|md))`")
            .Select(m => m.Groups[1].Value).Where(p => !Path.IsPathRooted(p) && !p.Split('/').Contains(".."))
            .Distinct().Take(maxReferences);
        return string.Join(", ", paths.Where(p => !File.Exists(Path.Combine(change.Original.Path.Value, p)))
            .Take(maxWarnings));
    }

    [RelayCommand]
    private async Task Preview(CancellationToken token)
    {
        if (Busy) return;
        Busy = true;
        Status = "Preparing a local preview…";
        Context = "";
        try
        {
            var change = Snapshot();
            var goal = Goal;
            Context = await Task.Run(() => _board.PreviewMemoryAsync(change, goal, token), token);
            var warnings = await Task.Run(() => MissingReferences(change), token);
            Status = warnings.Length > 0 ? $"Check missing repository paths · {warnings}" :
                Context.Length == 0 ? "No context configured." : $"Preview · {Context.Length:N0} characters. Nothing sent.";
        }
        catch (OperationCanceledException) { Status = "Preview cancelled."; }
        catch (Exception error) { Status = error.Message; }
        finally { Busy = false; }
    }

    /// <summary>
    /// Saves the complete draft in a single transaction and reports whether the window can close.
    /// </summary>
    public async Task<bool> SaveAsync()
    {
        if (Busy) return false;
        Busy = true;
        try
        {
            var change = Snapshot();
            await _worker.RunAsync(() =>
            {
                _board.SaveMemory(change);
                return true;
            });
            Status = "Memory saved.";
            return true;
        }
        catch (Exception error) { Status = error.Message; return false; }
        finally { Busy = false; }
    }

    partial void OnGoalChanged(string value) => Context = "";
    partial void OnTabChanged(int value)
    {
        if (value == PREVIEW_TAB) PreviewCommand.Execute(null);
    }

    partial void OnFilterChanged(string value)
    {
        OnPropertyChanged(nameof(Filtered));
        Selected = Filtered.FirstOrDefault();
    }

    public bool Changed
    {
        get
        {
            var policy = _project.Policy;
            return Stack != policy.Standards.Stack || Guidelines != policy.Standards.Guidelines ||
                Notes != policy.Memory || Architecture != policy.Knowledge.Architecture ||
                ShareSummaries != policy.Knowledge.ShareSummaries ||
                !Decisions.Select(d => d.Snapshot()).SequenceEqual(policy.Knowledge.Decisions) ||
                Outcomes.Any(o => !o.Excluded && string.IsNullOrWhiteSpace(o.Text) ||
                    o.Snapshot() != o.Task.SummaryOverride);
        }
    }

    public string Name => _project.Name;
    public ObservableCollection<DecisionDraft> Decisions { get; }
    public OutcomeDraft[] Outcomes { get; }
    public OutcomeDraft[] Filtered => string.IsNullOrWhiteSpace(Filter) ? Outcomes :
        Outcomes.Where(o => o.Task.Title.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase) ||
            o.Text.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
    [ObservableProperty] public partial OutcomeDraft? Selected { get; set; }
    [ObservableProperty] public partial int Tab { get; set; }
    [ObservableProperty] public partial bool Busy { get; set; }
    [ObservableProperty] public partial bool ShareSummaries { get; set; }
    [ObservableProperty] public partial string Stack { get; set; }
    [ObservableProperty] public partial string Guidelines { get; set; }
    [ObservableProperty] public partial string Architecture { get; set; }
    [ObservableProperty] public partial string Notes { get; set; }
    [ObservableProperty] public partial string Goal { get; set; }
    [ObservableProperty] public partial string Context { get; set; } = "";
    [ObservableProperty] public partial string Filter { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";

    private const int PREVIEW_TAB = 3;
    private readonly IBoard _board;
    private readonly IBoardWorker _worker;
    private readonly Project _project;
}
