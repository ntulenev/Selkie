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
    internal MemoryEditor(IProjectMemory board, IBoardWorker worker, IWorkspaceLibrary library, Project project, string goal)
    {
        _library = library;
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
        FindSuggestions();
    }

    [RelayCommand]
    private void FindSuggestions()
    {
        var seen = Decisions.Select(d => d.Reason).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = new List<Choice>();
        var themes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Outcomes.Where(o => !o.Excluded).Take(OutcomeLimit))
        {
            foreach (var sentence in row.Text.Split(['\n', '.', '!'], StringSplitOptions.TrimEntries |
                StringSplitOptions.RemoveEmptyEntries))
            {
                if (sentence.Length < MinimumHint || sentence.Length > ArchitectureDecision.MAX_REASON ||
                    !seen.Add(sentence)) continue;
                var kind = _indicators.FirstOrDefault(p => p.Value.Any(v =>
                    sentence.Contains(v, StringComparison.OrdinalIgnoreCase))).Key;
                if (kind == null) continue;
                results.Add(new Choice(sentence, $"{kind} · {row.Task.Title}"));
                if (kind == "Fix")
                    foreach (var word in sentence.Split(' ').Where(s => s.Length >= ThemeLength)
                        .Distinct(StringComparer.OrdinalIgnoreCase))
                        themes[word] = themes.GetValueOrDefault(word) + 1;
            }
        }
        Suggestions = results.Take(SuggestionLimit).ToArray();
        Suggestion = Suggestions.FirstOrDefault();
        var repeated = themes.Where(p => p.Value > 1).OrderByDescending(p => p.Value).Take(ThemeLimit)
            .Select(p => $"{p.Key} ({p.Value})");
        HintSummary = Suggestions.Length == 0 ? "No new hints in recent accepted summaries." :
            $"{Suggestions.Length} local suggestions. Repeated terms in fixes · {string.Join(", ", repeated.DefaultIfEmpty("none"))}";
    }

    partial void OnSuggestionChanged(Choice? value) => ProposedNote = value?.Value ?? "";

    [RelayCommand]
    private void Adopt(string target)
    {
        if (Suggestion == null || string.IsNullOrWhiteSpace(ProposedNote)) return;
        var note = ProposedNote.Trim();
        if (target == "personal")
        {
            EntryName = Suggestion.Label[..Math.Min(LibraryNameLimit, Suggestion.Label.Length)];
            EntryText = note;
            Tab = LibraryTab;
        }
        else if (target == "standards")
        {
            Guidelines = $"{Guidelines}\n{note}".Trim();
            Tab = 0;
        }
        else
        {
            Decisions.Insert(0, new DecisionDraft(new ArchitectureDecision
            {
                Title = Suggestion.Label[..Math.Min(ArchitectureDecision.MAX_TITLE, Suggestion.Label.Length)],
                Reason = note
            }));
            Tab = 1;
        }
        Status = "Review the draft before saving.";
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
            Status = Context.Length == 0 ? "No context configured." : $"Preview · {Context.Length:N0} characters. Nothing sent.";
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

    [RelayCommand]
    private Task StoreNote() => UpdateLibrary(false);

    [RelayCommand]
    private Task RemoveNote() => UpdateLibrary(true);

    private async Task UpdateLibrary(bool remove)
    {
        var old = _library.Data.Library;
        try
        {
            var name = EntryName.Trim();
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            var revised = new Dictionary<string, string>(old);
            if (remove) revised.Remove(name);
            else revised[name] = EntryText.Trim();
            _library.Data.Library = revised;
            _library.Data.Validate();
            await _library.SaveAsync();
            OnPropertyChanged(nameof(Entries));
            Status = remove ? "Note removed from the local library." : "Saved locally. Project context unchanged.";
        }
        catch (Exception ex) { _library.Data.Library = old; Status = ex.Message; }
    }

    [RelayCommand]
    private void UseNote(string target)
    {
        if (string.IsNullOrWhiteSpace(EntryText)) return;
        var note = EntryText.Trim();
        if (target == "standards") Guidelines = $"{Guidelines}\n\n{note}".Trim();
        else Architecture = $"{Architecture}\n\n{note}".Trim();
        Tab = 0;
        Status = "Review the updated draft. Save project memory to use it in future turns.";
    }

    partial void OnChosenChanged(string? value)
    {
        if (value == null || !_library.Data.Library.TryGetValue(value, out var text)) return;
        EntryName = value;
        EntryText = text;
    }

    partial void OnLibraryQueryChanged(string value) => OnPropertyChanged(nameof(Entries));

    public string[] Entries => _library.Data.Library.Where(pair =>
        pair.Key.Contains(LibraryQuery, StringComparison.OrdinalIgnoreCase) ||
        pair.Value.Contains(LibraryQuery, StringComparison.OrdinalIgnoreCase))
        .Select(p => p.Key).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    [ObservableProperty] public partial string LibraryQuery { get; set; } = "";
    [ObservableProperty] public partial string EntryName { get; set; } = "";
    [ObservableProperty] public partial string EntryText { get; set; } = "";
    [ObservableProperty] public partial string? Chosen { get; set; }
    private readonly IWorkspaceLibrary _library;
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
    private readonly IProjectMemory _board;
    private readonly IBoardWorker _worker;
    private readonly Project _project;
    [ObservableProperty] public partial Choice[] Suggestions { get; set; } = [];
    [ObservableProperty] public partial Choice? Suggestion { get; set; }
    [ObservableProperty] public partial string ProposedNote { get; set; } = "";
    [ObservableProperty] public partial string HintSummary { get; set; } = "";
    private const int MinimumHint = 12;
    private const int ThemeLength = 6;
    private const int OutcomeLimit = 50;
    private const int SuggestionLimit = 30;
    private const int ThemeLimit = 5;
    private const int LibraryNameLimit = 100;
    private const int LibraryTab = 4;
    private static readonly Dictionary<string, string[]> _indicators = new()
    {
        ["Rejected approach"] = ["rejected", "instead of", "avoided", "replaced", "отказ"],
        ["Fix"] = ["fixed", "resolved", "regression", "bug", "исправ"],
        ["Decision"] = ["because", "chose", "decided", "architecture", "решен"],
        ["Convention"] = ["prefer", "always", "use ", "library", "pattern", "использ"]
    };
}
