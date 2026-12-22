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
            PlanMode.Supervised => "Automatic starts wait for review. You can still start a card manually. Automatic delivery is off.",
            PlanMode.Assisted => "One card at a time. Continue after acceptance or policy-approved automatic merge.",
            _ => "Run eligible cards in parallel within project limits. Project checks and permissions still apply."
        };
        Mode.SelectedValue = last?.Mode ?? PlanMode.Supervised;
        Limit.Text = (last?.Tokens ?? 0).ToString();
        Reload(approved ?? last?.Cards.ToArray() ?? []);
        Cards.SelectionChanged += (_, _) => UpdateStatus();
        Limit.TextChanged += (_, _) => UpdateStatus();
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
        var locked = active || _changing;
        Cards.IsEnabled = Mode.IsEnabled = Limit.IsEnabled = !locked;
        var last = _board.Project!.Policy.LastPlan;
        var pending = plan != null && _board.HasPlanWorkers;
        PauseRun.IsEnabled = active && !_changing;
        StopRun.IsEnabled = (active || pending) && !_changing;
        CopyReport.IsEnabled = selected.Length > 0;
        var available = _board.CanStartPlan;
        var reason = StartRestriction(selected, available);
        StartRun.IsEnabled = !_changing && reason.Length == 0;
        var grants = selected.Count(item => item.FullAccess);
        var access = grants == 1 ? "1 full access grant" : $"{grants} full access grants";
        SelectionStatus.Text = $"{selected.Length} selected · {access}" +
            (reason.Length == 0 ? "" : $"   ·   {reason}");
        ContinueRun.IsEnabled = !_changing && available && !pending && last != null &&
            (last.Tokens == 0 || last.Used < last.Tokens) && CanResume(last);
        var history = string.Join(Environment.NewLine, (last?.Timeline.Reverse() ?? [])
            .Concat(_board.Project.Policy.PreviousRuns.Reverse()));
        if (History.Text != history) History.Text = history;
        var stats = plan == null ? last == null ? "" : $"   ·   Last run {last.Used:N0} tokens" :
            $"   ·   {_board.ReportedTokens:N0} tokens   ·   {(DateTimeOffset.UtcNow - plan.Started):g} since start";
        ProgressText.Text = $"{_board.Project!.Name}   /   {Bar.Value} of {selected.Length} done{stats}";
    }

    private string StartRestriction(WorkItem[] selected, bool available)
    {
        if (_board.Running) return _board.MonitoredPlan != null ? "Run active" : "Pause the scheduler first.";
        if (selected.Length == 0) return "Select tasks to start a run.";
        if (selected.Length > PlanRun.MaxCards) return $"Select up to {PlanRun.MaxCards} tasks.";
        if (selected.All(item => item.Stage == Stage.Done)) return "All selected tasks are complete.";
        if (!long.TryParse(Limit.Text, out var budget) || budget < 0 || budget > PlanRun.MaxBudget)
            return $"Enter a token limit from 0 to {PlanRun.MaxBudget:N0}.";
        if (!available) return "Wait for active tasks and Git operations across all projects to finish.";
        if (HasMissingDependencies(selected)) return "Include unfinished prerequisites.";
        return "";
    }

    private bool CanResume(PlanRun run)
    {
        var ids = run.Cards.ToHashSet();
        var saved = _items.Where(item => ids.Contains(item.Id)).ToArray();
        return saved.Length == ids.Count && saved.Any(item => item.Stage != Stage.Done) &&
            !HasMissingDependencies(saved);
    }

    private bool HasMissingDependencies(WorkItem[] selected)
    {
        var dependencies = selected.SelectMany(item => item.Dependencies).ToHashSet();
        dependencies.ExceptWith(selected.Select(item => item.Id));
        return dependencies.Count != 0 && _items.Any(item =>
            dependencies.Contains(item.Id) && item.Stage != Stage.Done);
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
        if (_changing) return;
        _changing = true;
        UpdateStatus();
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
        finally
        {
            _changing = false;
            UpdateStatus();
        }
    }

    private async void Run(object sender, RoutedEventArgs e)
    {
        if (_changing) return;
        _changing = true;
        UpdateStatus();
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
        finally
        {
            _changing = false;
            UpdateStatus();
        }
    }

    private async void Pause(object sender, RoutedEventArgs e) => await Halt(false);

    private async void Stop(object sender, RoutedEventArgs e) => await Halt(true);

    private async Task Halt(bool stop)
    {
        if (_changing) return;
        _changing = true;
        UpdateStatus();
        try
        {
            if (_board.MonitoredPlan == null) return;
            var cancelled = await _board.HaltBatchAsync(stop);
            Notice.Text = !stop ?
                "Paused. Active tasks finish. Resume keeps the budget. Run selected starts a new session." :
                cancelled > 0 ? $"Cancellation requested for {cancelled} plan worker(s)." :
                "No plan workers to cancel. Stop manually started tasks on the board.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
        finally
        {
            _changing = false;
            UpdateStatus();
        }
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

    private bool _changing;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private IReadOnlyList<WorkItem> _items = [];
    private readonly BoardViewModel _board;
}
