using System.Windows;
using System.Windows.Threading;
using System.Windows.Input;
using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;
using Selkie.Presentation;

namespace Selkie.App;

/// <summary>
/// Owns the board refresh timer for the lifetime of the WPF window.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// Attaches the live workspace to its screen.
    /// </summary>
    /// <param name="screen">
    /// Board commands and observable state.
    /// </param>
    public MainWindow(IBoardScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        InitializeComponent();
        DataContext = screen;
        _timer.Tick += (_, _) => screen.RefreshIfChanged();
        Loaded += (_, _) => _timer.Start();
        Closing += (_, _) =>
        {
            if (screen is BoardViewModel board) board.GenerateCommand.Cancel();
            screen.RefreshIfChanged();
        };
        Closed += (_, _) => _timer.Stop();
    }

    private void ToggleProjects(object sender, RoutedEventArgs e) =>
        Projects.Visibility = Projects.IsVisible ? Visibility.Collapsed : Visibility.Visible;

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void ToggleMaximized(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        _origin = e.GetPosition(this);
        _dragged = (e.OriginalSource as FrameworkElement)?.DataContext as Card;
    }

    private void DragCard(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragged?.Task.Stage != Stage.Todo) return;
        var distance = e.GetPosition(this) - _origin;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var card = _dragged;
        _dragged = null;
        DragDrop.DoDragDrop((DependencyObject)sender, card, DragDropEffects.Move);
    }

    private void DropCard(object sender, DragEventArgs e)
    {
        if (DataContext is BoardViewModel board && e.Data.GetData(typeof(Card)) is Card source &&
            (e.OriginalSource as FrameworkElement)?.DataContext is Card target)
            board.DropCard(source.Task, target.Task);
    }

    private Card? _dragged;
    private Point _origin;
    private static readonly TimeSpan _refreshInterval = TimeSpan.FromMilliseconds(350);
    private readonly DispatcherTimer _timer = new() { Interval = _refreshInterval };
}
