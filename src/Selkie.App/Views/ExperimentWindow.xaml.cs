using System.Windows;
using System.Windows.Controls;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Reviews alternative implementations using the task board and its existing snapshot checks.
/// </summary>
public partial class ExperimentWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal ExperimentWindow(Window owner, BoardViewModel board)
    {
        InitializeComponent();
        Owner = owner;
        WindowBounds.Fit(this);
        _board = board;
        RefreshList();
        Closing += (_, e) => e.Cancel = !IsEnabled;
    }

    private void RefreshList()
    {
        _items = _board.Roadmap.Where(t => t.Roadmap.StartsWith("Experiment / ")).Reverse().ToArray();
        Variants.ItemsSource = _items.Select(t => new Choice(t.Id.ToString(), $"{t.Roadmap} · {t.Title} · {t.Stage}"));
        Variants.SelectedIndex = 0;
    }

    private void Pick(object sender, SelectionChangedEventArgs e)
    {
        _snapshot = null;
        _item = Variants.SelectedIndex < 0 ? null : _items[Variants.SelectedIndex];
        Review.Text = _item == null ? "" : $"{_item.Description}\n\n{_item.Result}";
    }

    private async void Create(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        try
        {
            await _board.ExperimentAsync(Goal.Text, Options.Text);
            RefreshList();
            Status.Text = "Cards queued. Start them from the board.";
        }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { IsEnabled = true; }
    }

    private void Open(object sender, RoutedEventArgs e)
    {
        if (_item is not { Isolated: true, BaseRevision: not null } variant)
        { Status.Text = "Start the variant on the board first."; return; }
        Selected = variant;
        DialogResult = true;
    }

    private void Inspect(object sender, RoutedEventArgs e) => Change(GitAction.Inspect);
    private void Commit(object sender, RoutedEventArgs e) => Change(GitAction.Commit);
    private void Merge(object sender, RoutedEventArgs e) => Change(GitAction.MergeAndAccept);
    private void Retire(object sender, RoutedEventArgs e) => Change(GitAction.Cleanup);

    private async void Change(GitAction action)
    {
        if (_item == null) return;
        try
        {
            if (action != GitAction.Inspect)
            {
                if (_snapshot == null) throw new InvalidOperationException("Inspect the latest files first.");
                if (action == GitAction.MergeAndAccept && _items.Any(t => t.Roadmap == _item.Roadmap &&
                    t.Id != _item.Id && t.Stage == Stage.Done))
                    throw new InvalidOperationException("This experiment already has an accepted variant.");
                var question = action switch
                {
                    GitAction.Commit => "Commit every pending change",
                    GitAction.Cleanup => "Remove the clean, integrated worktree",
                    _ => $"Merge this branch into {_snapshot.Target} and accept"
                };
                if (Dialogs.Confirm(this, $"{question} for {_item.Title}?", "Review experiment",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            }
            IsEnabled = false;
            _snapshot = await _board.StudioGitAsync(_item, action, _snapshot, CancellationToken.None);
            Review.Text = _snapshot.Diff;
            Status.Text = _snapshot.HasConflicts ? _snapshot.Conflicts : $"{action} · {_snapshot.Branch}";
            if (action is GitAction.MergeAndAccept or GitAction.Cleanup) RefreshList();
        }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { IsEnabled = true; }
    }

    internal WorkItem? Selected { get; private set; }
    private readonly BoardViewModel _board;
    private WorkItem[] _items = [];
    private WorkItem? _item;
    private GitReview? _snapshot;
}
