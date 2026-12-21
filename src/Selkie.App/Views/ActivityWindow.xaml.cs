using System.Windows;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Persistence;
using Selkie.Presentation;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Combines recent task milestones, idea updates, service launches and commits from one project.
/// </summary>
public partial class ActivityWindow : Window
{
    internal ActivityWindow(MainWindow owner, BoardViewModel board, IGitHistory? git)
    {
        InitializeComponent();
        Owner = owner;
        WindowBounds.Fit(this);
        _board = board;
        _git = git;
        Heading.Text = $"Activity   /   {board.Project!.Name}";
        Kind.ItemsSource = new[] { "All activity", "Task", "Conversation", "Run", "Commit" }
            .Select(k => new Choice(k, k));
        Kind.SelectedIndex = 0;
        Loaded += Refresh;
        Closed += (_, _) => _stop.Cancel();
    }

    private async void Refresh(object sender, RoutedEventArgs e)
    {
        if (_board.Project is not { } project || !Reload.IsEnabled) return;
        Reload.IsEnabled = false;
        Status.Text = "Reading recent activity…";
        var rows = new List<Entry>();
        var errors = new List<string>();
        var owner = (MainWindow)Owner;
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { project.Path.Value };
        try
        {
            foreach (var task in _board.Roadmap)
            {
                if (task.Isolated) roots.Add(GitWorkspace.Location(project, task));
                void Add(DateTime time, string state) => rows.Add(new Entry
                {
                    At = time, Kind = "Task", Title = $"{state} · {task.Title}",
                    Body = () => $"{task.Stage} · Attempt {task.Attempt}\n\n{task.Description}\n\n{task.Reason ?? task.Result}",
                    Open = () => _board.PickMatchCommand.Execute(new TaskAlert(project, task))
                });
                Add(task.CreatedAt, "Created");
                if (task.StartedAt is { } start) Add(start, "Started");
                if (task.CompletedAt is { } finished) Add(finished, "Finished");
            }
            foreach (var run in _board.Workspace.LaunchHistory.Where(r => roots.Contains(r.Root)))
                rows.Add(new Entry
                {
                    At = run.Started, Kind = "Run", Title = run.Name,
                    Body = () => $"Started on this PC\n\n{run.Root}\n\nOpen Studio to inspect current services.",
                    Open = () => owner.OpenStudio(this, new RoutedEventArgs())
                });
            try
            {
                foreach (var idea in await _board.SearchIdeasAsync(""))
                    rows.Add(new Entry
                    {
                        At = idea.Updated, Kind = "Conversation", Title = idea.Draft.Title,
                        Body = () => idea.Draft.Messages.LastOrDefault()?.Text ?? idea.Draft.Input,
                        Open = () => _board.OpenIdea(idea)
                    });
            }
            catch (Exception ex) { errors.Add(ex.GetBaseException().Message); }
            if (_git != null && !_stop.IsCancellationRequested)
            {
                try
                {
                    var history = await _git.TimelineAsync(project.Path, false, 0, CommitLimit, _stop.Token);
                    foreach (var commit in history.Commits)
                        rows.Add(new Entry
                        {
                            At = commit.Authored.UtcDateTime, Kind = "Commit", Title = commit.Subject,
                            Body = () => $"{commit.Author}\n{commit.Id}\n\n{commit.References}\n\nOpen Git history to view the diff.",
                            Open = owner.OpenHistory
                        });
                }
                catch (Exception ex) { errors.Add(ex.GetBaseException().Message); }
            }
            if (_stop.IsCancellationRequested) return;
            _rows = rows.OrderByDescending(row => row.At).ToList();
            _hint = errors.Count == 0 ? $"Local time · latest {CommitLimit} commits and recent conversations" :
                string.Join(" · ", errors);
            Filter(sender, e);
        }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { Reload.IsEnabled = true; }
    }

    private void Filter(object sender, RoutedEventArgs e)
    {
        if (Kind?.SelectedItem is not Choice choice || Entries == null) return;
        var text = Query.Text.Trim();
        var rows = _rows.Where(r => (Kind.SelectedIndex == 0 || r.Kind == choice.Value) &&
            r.Title.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(DisplayLimit).ToArray();
        Entries.ItemsSource = rows;
        Entries.SelectedIndex = 0;
        Status.Text = $"{rows.Length} shown · up to {DisplayLimit} matches · {_hint}";
    }

    private void SelectEntry(object sender, RoutedEventArgs e)
    {
        var entry = Entries.SelectedItem as Entry;
        NameLabel.Text = entry?.Title ?? "";
        Details.Text = entry?.Body() ?? "";
        Open.IsEnabled = entry != null;
        Open.Content = entry?.Kind switch
        {
            "Task" => "Show task", "Conversation" => "Read conversation", "Run" => "Open Studio",
            "Commit" => "Git history", _ => "Open"
        };
    }

    private void Follow(object sender, RoutedEventArgs e)
    {
        if (Entries.SelectedItem is not Entry entry) return;
        OpenSelected = entry.Open;
        Close();
    }

    /// <summary>
    /// Defers detail text and navigation until the operator chooses a row.
    /// </summary>
    private sealed record Entry
    {
        public string When => At.ToLocalTime().ToString("ddd, dd MMM yyyy   HH:mm");
        public required DateTime At { get; init; }
        public required string Kind { get; init; }
        public required string Title { get; init; }
        public required Func<string> Body { get; init; }
        public required Action Open { get; init; }
    }

    internal Action? OpenSelected { get; private set; }
    private const int CommitLimit = 200;
    private const int DisplayLimit = 500;
    private readonly CancellationTokenSource _stop = new();
    private readonly BoardViewModel _board;
    private readonly IGitHistory? _git;
    private List<Entry> _rows = [];
    private string _hint = "";
}
