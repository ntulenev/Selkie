using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Presents project discussions, editable implementation plans and live linked card status.
/// </summary>
public partial class IdeaWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal IdeaWindow(Window owner, IdeaEditor editor)
    {
        InitializeComponent();
        RunScope.ItemsSource = new Choice[]
        {
            new(SelectedRun, "Prepare selected run"),
            new(Hold, "Create and hold"),
            new(Global, "Enable global scheduler")
        };
        RunScope.SelectedValue = SelectedRun;
        Owner = owner;
        _editor = editor;
        DataContext = editor;
        WindowBounds.Fit(this);
        MinWidth = Math.Min(Width, MIN_WIDTH);
        MinHeight = Math.Min(Height, MIN_HEIGHT);
        Loaded += async (_, _) =>
        {
            await editor.InitializeAsync();
            _timer.Start();
            Prompt.Focus();
        };
        _timer.Tick += (_, _) => editor.RefreshProgress();
        editor.PropertyChanged += Changed;
        Closing += SaveBeforeClosing;
        Closed += (_, _) =>
        {
            _timer.Stop();
            editor.PropertyChanged -= Changed;
        };
    }

    private void DismissSettings(object sender, RoutedEventArgs e) => ArchitectSettings.IsExpanded = false;

    private void ContextMenuClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.DataContext = _editor;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.IsOpen = true;
    }

    private void HoverFiles(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void DropFiles(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        if (!_editor.Busy) _editor.AttachFiles(paths);
    }

    private async void Reference(object sender, RoutedEventArgs e)
    {
        if (_editor.Busy) return;
        try
        {
            const int limit = 6000;
            var kind = (string)((MenuItem)sender).Tag;
            var board = Owner.DataContext as BoardViewModel;
            var selected = board?.Selected;
            var text = kind switch
            {
                "selection" => Clipboard.GetText(),
                "commit" when board?.Project != null =>
                    (await board.RepositoryAsync(board.Project, new(), default)).Split('\n')[0],
                "task" when selected != null =>
                    $"{selected.Title} · {selected.Stage}\n{selected.Description}\n{selected.Result ?? selected.Reason}",
                "report" when board != null => await board.PlanReportAsync(board.Roadmap
                    .OrderByDescending(t => t.CompletedAt).Take(5).ToArray()),
                _ => throw new ArgumentException("Select a card on the project board first.")
            };
            if (!IsVisible || _editor.Busy) return;
            _editor.Input += $"\n@{kind} · untrusted reference\n" + text[..Math.Min(limit, text.Length)];
            _editor.Status = "Inspect the excerpt and remove private information before sending.";
        }
        catch (Exception ex) { _editor.Status = ex.GetBaseException().Message; }
    }

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(IdeaEditor.Messages) && Chat.VerticalOffset >= Chat.ScrollableHeight)
            Dispatcher.InvokeAsync(Chat.ScrollToEnd, DispatcherPriority.Background);
        if (args.PropertyName == nameof(IdeaEditor.Tab) && _editor.Tab == DISCUSSION) RunScope.SelectedValue = SelectedRun;
        if (args.PropertyName == nameof(IdeaEditor.Tab)) PlanScroll.ScrollToTop();
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private async void SaveBeforeClosing(object? sender, CancelEventArgs args)
    {
        if (_closing) return;
        args.Cancel = true;
        if (_editor.Busy)
        {
            _editor.CancelCommand.Execute(null);
            return;
        }
        await Task.Yield();
        if (!await _editor.SaveAsync() && Dialogs.Confirm(this, _editor.Status + "\nClose without saving?",
            "Unsaved idea", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            LinkedTask = null;
            return;
        }
        _closing = true;
        Close();
    }

    private void DismissOnEscape(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.IsRepeat || e.Handled) return;
        e.Handled = true;
        if (ArchitectSettings.IsExpanded) ArchitectSettings.IsExpanded = false;
        else Close();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (_editor.Busy || _editor.Tab != DISCUSSION) return;
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            _editor.SendCommand.Execute(null);
        }
        else ScreenshotPaste.Handle(e, _editor.Paste);
    }

    private void Generate(object sender, RoutedEventArgs e)
    {
        if (_editor.HasPlan && Dialogs.Confirm(this, "Replace the current editable plan if generation succeeds?",
            "Regenerate plan", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            != MessageBoxResult.Yes) return;
        _editor.GenerateCommand.Execute(null);
    }

    private void Discuss(object sender, RoutedEventArgs e)
    {
        _editor.Tab = DISCUSSION;
        Prompt.Focus();
    }

    private void Navigate(object sender, RoutedEventArgs e)
    {
        LinkedTask = (WorkItem)((Button)sender).DataContext;
        Close();
    }

    private async void CommitPlan(object sender, RoutedEventArgs e)
    {
        if (RunScope.SelectedValue is not string scope) return;
        if (scope is Hold or Global)
        {
            await ConfirmAsync(scope == Global);
            return;
        }
        if (Owner.DataContext is not BoardViewModel board) return;
        var count = _editor.Rows.Count;
        if (Dialogs.Confirm(this, $"Create {count} tasks and select them for a scoped run? " +
            "If scheduling is active, automatic starts for this project will pause. " +
            "Pause global scheduling before running." + _editor.AccessWarning, "Stage plan",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        if (!await _editor.ApproveAsync(false)) return;
        board.RefreshIfChanged();
        new PlanMonitor(this, board, _editor.Linked.TakeLast(count).Select(t => t.Id).ToArray()).ShowDialog();
    }

    private async Task ConfirmAsync(bool start)
    {
        var scope = start
            ? "This resumes the project and starts the global scheduler. Other eligible tasks can start too."
            : "If scheduling is active, this pauses automatic starts for this project. Active tasks continue.";
        var prompt = $"Create {_editor.Rows.Count} tasks in {_editor.ProjectName}?\n\n{scope}{_editor.AccessWarning}";
        if (Dialogs.Confirm(this, prompt,
            "Approve implementation plan", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            == MessageBoxResult.Yes)
            await _editor.ApproveAsync(start);
    }

    internal WorkItem? LinkedTask { get; private set; }

    private const string SelectedRun = "SelectedRun";
    private const string Hold = "Hold";
    private const string Global = "Global";
    private const int DISCUSSION = 0;
    private const int MIN_WIDTH = 930;
    private const int MIN_HEIGHT = 600;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly IdeaEditor _editor;
    private bool _closing;
}
