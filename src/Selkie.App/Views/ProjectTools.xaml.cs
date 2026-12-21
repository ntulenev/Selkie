using System.Windows;
using System.Windows.Input;
using Selkie.Abstractions;
using Selkie.Models.Board;
using System.Windows.Controls;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Shows a cancellable inspection for one selected project.
/// </summary>
public partial class ProjectTools : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal ProjectTools(Window owner, BoardViewModel board, IEnvironmentProbe probe)
    {
        InitializeComponent();
        Owner = owner;
        _board = board;
        _probe = probe;
        _project = board.Project ?? throw new InvalidOperationException("Select a project first.");
        DataContext = _project;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Closed += (_, _) => _lifetime.Cancel();
        Increment.ItemsSource = Enum.GetValues<ReleaseBump>().Select(value => new { Value = value, Label = value.ToString() });
        Increment.SelectedValue = ReleaseBump.Patch;
        Increment.SelectionChanged += (_, _) => ResetPreview();
        Loaded += Inspect;
    }

    private async void Inspect(object sender, RoutedEventArgs e)
    {
        if (!Run.IsEnabled) return;
        Run.IsEnabled = false;
        Status.Text = "Checking local tools…";
        Findings.ItemsSource = null;
        try
        {
            var results = await Task.Run(() => _probe.InspectAsync(_project, _lifetime.Token));
            if (results.Any(f => f.Name == "Sandbox" && (f.Warning || f.Blocks)))
            {
                Findings.ItemsSource = results;
                Status.Text = "Sandbox unavailable. Rechecking once in five seconds…";
                await Task.Delay(_recheck, _lifetime.Token);
                results = await Task.Run(() => _probe.InspectAsync(_project, _lifetime.Token));
            }
            Findings.ItemsSource = results;
            Status.Text = results.Any(f => f.Blocks) ? "Resolve blocked checks before starting work." :
                results.Any(f => f.Warning) ? "Required checks passed. Review the warnings above." :
                "All checks passed.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) { Status.Text = error.GetBaseException().Message; }
        finally { Run.IsEnabled = true; }
    }

    private async void Preview(object sender, RoutedEventArgs e)
    {
        ContextPreview.Text = "Reading project context…";
        try
        {
            var text = await _board.PreviewContextAsync(_project, _lifetime.Token);
            ContextPreview.Text = text.Length == 0 ? "No project guidance configured. Open Project memory to add it." : text;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) { ContextPreview.Text = error.GetBaseException().Message; }
    }

    private void ResetPreview()
    {
        Create.IsEnabled = false;
        ReleaseText.Text = "";
        _preview = null;
        _candidate = null;
        ReleaseStatus.Text = "";
    }

    private async void CalculateTag(object sender, RoutedEventArgs e) => await ReleaseAsync(null);

    private async void ConfirmTag(object sender, RoutedEventArgs e)
    {
        if (_preview is not { } preview) return;
        var question = $"Create local tag {preview.Tag} on {preview.Branch} at {preview.Revision}?";
        if (Dialogs.Confirm(this, question, "Confirm local release", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await ReleaseAsync(preview);
    }

    private async Task ReleaseAsync(ReleasePlan? confirmation)
    {
        ResetPreview();
        Calculate.IsEnabled = Increment.IsEnabled = false;
        ReleaseText.Text = "Checking the project branch…";
        try
        {
            var bump = (ReleaseBump)Increment.SelectedValue;
            var plan = await _board.ReleaseAsync(_project, bump, confirmation, _lifetime.Token);
            _candidate = plan;
            ExistingTag.Text = plan.Tag;
            if (confirmation != null)
            {
                ReleaseText.Text = $"Created {plan.Tag} locally at {plan.Revision}.";
                return;
            }
            _preview = plan;
            var previous = plan.Previous.Length == 0 ? "Initial version" : plan.Previous;
            ReleaseStatus.Text = $"Suggested increment from commit subjects · {plan.Suggest()}. Review before tagging.";
            ReleaseText.Text = $"# {plan.Tag} · {previous} → {plan.Branch} · {plan.Revision}\n\n- " +
                plan.Notes.ReplaceLineEndings("\n- ");
            Create.IsEnabled = true;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) { ReleaseText.Text = error.GetBaseException().Message; }
        finally { Calculate.IsEnabled = Increment.IsEnabled = true; }
    }

    private void LoadRoadmap(object sender, RoutedEventArgs e)
    {
        var items = _board.Roadmap.OrderBy(t => t.Roadmap).ThenBy(t => t.Position).ToArray();
        Progress.Text = string.Join("    ·    ", items.GroupBy(t => t.Roadmap.Split('/')[0].Trim())
            .Select(g => $"{(g.Key == "" ? "Unplanned" : g.Key)}   {g.Count(t => t.Stage == Stage.Done)}/{g.Count()} done"));
        Backlog.ItemsSource = items;
        Band.ItemsSource = Enum.GetValues<Priority>().Select(value => new { Value = value, Label = value.ToString() });
        Band.SelectedValue = Priority.Normal;
    }

    private void Trace(object sender, SelectionChangedEventArgs e)
    {
        Links.Children.Clear();
        if (Backlog.SelectedItems.Count != 1 || Backlog.SelectedItem is not WorkItem item) return;
        Route.Text = item.Roadmap;
        Band.SelectedValue = item.Priority;
        foreach (var other in Backlog.Items.OfType<WorkItem>())
        {
            var direction = item.Dependencies.Contains(other.Id) ? "Needs ← " :
                other.Dependencies.Contains(item.Id) ? "Unlocks → " : null;
            if (direction == null) continue;
            var button = new Button { Content = direction + other.Title, Margin = new Thickness(2) };
            button.Click += (_, _) =>
            {
                Backlog.SelectedItem = other;
                Backlog.ScrollIntoView(other);
            };
            Links.Children.Add(button);
        }
    }

    private async void Assign(object sender, RoutedEventArgs e)
    {
        try
        {
            var items = Backlog.SelectedItems.Cast<WorkItem>().ToArray();
            await _board.PlanTasksAsync(items, Route.Text, (Priority)Band.SelectedValue);
            LoadRoadmap(sender, e);
            Status.Text = $"Updated {items.Length} cards.";
        }
        catch (Exception error) { Status.Text = error.GetBaseException().Message; }
    }

    private async void Analyze(object sender, RoutedEventArgs e)
    {
        Report.Text = "Reading task history…";
        try { Report.Text = await _board.AnalyticsAsync(_lifetime.Token); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) { Report.Text = error.GetBaseException().Message; }
    }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private void MoveWindow(object sender, MouseButtonEventArgs e) => DragMove();

    private ReleasePlan? _preview;
    private readonly CancellationTokenSource _lifetime = new();
    private static readonly TimeSpan _recheck = TimeSpan.FromSeconds(5);
    private readonly BoardViewModel _board;
    private readonly Project _project;
    private readonly IEnvironmentProbe _probe;
}
