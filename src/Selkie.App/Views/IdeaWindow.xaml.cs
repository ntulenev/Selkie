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
    internal IdeaWindow(Window owner, IdeaEditor editor)
    {
        InitializeComponent();
        Owner = owner;
        _editor = editor;
        DataContext = editor;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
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

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(IdeaEditor.Messages))
            Dispatcher.InvokeAsync(Chat.ScrollToEnd, DispatcherPriority.Background);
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
        if (!await _editor.SaveAsync() && MessageBox.Show(this, _editor.Status + "\nClose without saving?",
            "Unsaved idea", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            LinkedTask = null;
            return;
        }
        _closing = true;
        Close();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(); return; }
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
        if (_editor.HasPlan && MessageBox.Show(this, "Replace the current editable plan if generation succeeds?",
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

    private async void StagePlan(object sender, RoutedEventArgs e)
    {
        if (Owner.DataContext is not BoardViewModel board) return;
        var count = _editor.Rows.Count;
        if (MessageBox.Show(this, $"Create {count} tasks and select them for a scoped run? " +
            "Pause global scheduling before running.", "Stage plan", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        if (!await _editor.ApproveAsync(false)) return;
        board.RefreshIfChanged();
        new PlanMonitor(this, board, _editor.Linked.TakeLast(count).Select(t => t.Id).ToArray()).ShowDialog();
    }

    private async void Create(object sender, RoutedEventArgs e) => await ConfirmAsync(false);

    private async void Start(object sender, RoutedEventArgs e) => await ConfirmAsync(true);

    private async Task ConfirmAsync(bool start)
    {
        var scope = start
            ? "This resumes the project and starts the global scheduler. Other eligible tasks can start too."
            : "If scheduling is active, this pauses automatic starts for this project. Active tasks continue.";
        if (MessageBox.Show(this, $"Create {_editor.Rows.Count} tasks in {_editor.ProjectName}?\n\n{scope}",
            "Approve implementation plan", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            == MessageBoxResult.Yes)
            await _editor.ApproveAsync(start);
    }

    internal WorkItem? LinkedTask { get; private set; }

    private const int DISCUSSION = 0;
    private const int MIN_WIDTH = 930;
    private const int MIN_HEIGHT = 650;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly IdeaEditor _editor;
    private bool _closing;
}
