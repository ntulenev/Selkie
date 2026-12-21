using System.Windows;
using System.Windows.Threading;
using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Reviews plan membership and monitors the committed board while the scheduler runs.
/// </summary>
public partial class PlanMonitor : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal PlanMonitor(Window owner, BoardViewModel board, IReadOnlyList<WorkItemId>? approved = null)
    {
        InitializeComponent();
        Owner = owner;
        WindowBounds.Fit(this);
        _board = board;
        var last = board.Project!.Policy.LastPlan;
        Mode.ItemsSource = Enum.GetValues<PlanMode>().Select(value => new { Value = value, Label = value.ToString() });
        Mode.SelectionChanged += (_, _) => Hint.Text = Mode.SelectedValue switch
        {
            PlanMode.Supervised => "One card at a time. Review every result manually. Automatic delivery is off.",
            PlanMode.Assisted => "One card at a time. Continue after acceptance or policy-approved automatic merge.",
            _ => "Run eligible cards in parallel within project limits. Project checks and permissions still apply."
        };
        Mode.SelectedValue = last?.Mode ?? PlanMode.Supervised;
        Limit.Text = (last?.Tokens ?? 0).ToString();
        Reload(approved ?? last?.Cards.ToArray() ?? []);
        Cards.SelectionChanged += (_, _) => UpdateStatus();
        _timer.Tick += (_, _) => Reload(Selection());
        Closed += (_, _) => _timer.Stop();
        _timer.Start();
    }

    private WorkItemId[] Selection() => Cards.SelectedItems.Cast<WorkItem>().Select(t => t.Id).ToArray();

    private void Reload(IReadOnlyList<WorkItemId> selected)
    {
        var next = _board.Roadmap;
        if (!_items.SequenceEqual(next))
        {
            _items = next;
            Cards.ItemsSource = next;
            foreach (var task in next.Where(t => selected.Contains(t.Id))) Cards.SelectedItems.Add(task);
        }
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var selected = Cards.SelectedItems.Cast<WorkItem>().ToArray();
        Bar.Maximum = Math.Max(1, selected.Length);
        Bar.Value = selected.Count(t => t.Stage == Stage.Done);
        var plan = _board.MonitoredPlan;
        var active = plan != null && _board.Running;
        Cards.IsEnabled = Mode.IsEnabled = Limit.IsEnabled = !active;
        var last = _board.Project!.Policy.LastPlan;
        ContinueRun.IsEnabled = !_board.Running && last != null;
        var history = string.Join(Environment.NewLine, (last?.Timeline.Reverse() ?? [])
            .Concat(_board.Project.Policy.PreviousRuns.Reverse()));
        if (History.Text != history) History.Text = history;
        var stats = plan == null ? last == null ? "" : $"   ·   Last run {last.Used:N0} tokens" :
            $"   ·   {_board.ReportedTokens:N0} tokens   ·   {(DateTimeOffset.UtcNow - plan.Started):g} since start";
        ProgressText.Text = $"{_board.Project!.Name}   /   {Bar.Value} of {selected.Length} done{stats}";
    }

    private void Diagram(object sender, RoutedEventArgs e)
    {
        var cards = Cards.SelectedItems.Cast<WorkItem>().Take(PlanRun.MaxCards).ToArray();
        var rows = new List<string>();
        foreach (var card in cards)
        {
            var parents = _items.Where(t => card.Dependencies.Contains(t.Id)).Select(t => t.Title);
            rows.Add($"{string.Join(" + ", parents.DefaultIfEmpty("Start"))}   →   {card.Title}");
            foreach (var other in cards.TakeWhile(t => t != card).Where(t => QueuePolicy.Overlaps(card, t)))
                rows.Add($"    Same file · serialize {other.Title} ↔ {card.Title}");
        }
        Edges.Text = string.Join(Environment.NewLine, rows);
    }

    private async void Resume(object sender, RoutedEventArgs e)
    {
        try
        {
            var run = _board.Project!.Policy.LastPlan ?? throw new InvalidOperationException("No run saved.");
            var tasks = run.Cards.Select(id => _board.Roadmap.Single(t => t.Id == id)).ToList();
            var text = $"{run.Mode} · {run.Used:N0} tokens used · limit {run.Tokens:N0} (0 is unlimited)\n" +
                "Resume pending work and retry interrupted or transiently failed cards with their current settings?\n\n" +
                string.Join("\n", tasks.Select(t => $"{(t.CanRecover ? "Retry" : t.Stage.ToString())} · {t.Title}" + (t.FullAccess ? " · FULL ACCESS" : "")));
            if (Dialogs.Confirm(this, text, "Resume last run", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Mode.SelectedValue = run.Mode;
            Limit.Text = run.Tokens.ToString();
            Cards.UnselectAll();
            foreach (var task in tasks) Cards.SelectedItems.Add(task);
            await _board.StartBatchAsync(run);
            Notice.Text = "Resumed. Review or retry any remaining blocked cards.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private async void Run(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!long.TryParse(Limit.Text, out var budget)) throw new ArgumentException("Enter a token limit or 0.");
            var run = new PlanRun { Cards = [.. Selection()], Mode = (PlanMode)Mode.SelectedValue, Tokens = budget };
            run.Validate();
            await _board.StartBatchAsync(run);
            Notice.Text = "Only selected cards can start automatically. Zero disables the plan limit.";
            Reload(run.Cards);
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private async void Pause(object sender, RoutedEventArgs e) => await Halt(false);

    private async void Stop(object sender, RoutedEventArgs e) => await Halt(true);

    private async Task Halt(bool stop)
    {
        try
        {
            if (_board.MonitoredPlan == null) return;
            await _board.HaltBatchAsync(stop);
            Notice.Text = stop ? "Cancellation requested. Retry interrupted cards on the board." :
                "Paused. Active tasks finish. Resume keeps the budget. Run selected starts a new session.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private async void Report(object sender, RoutedEventArgs e)
    {
        try
        {
            var report = await _board.PlanReportAsync(Cards.SelectedItems.Cast<WorkItem>().ToArray());
            Clipboard.SetText(report);
            Notice.Text = "Report copied. Review local results before sharing.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private IReadOnlyList<WorkItem> _items = [];
    private readonly BoardViewModel _board;
}
