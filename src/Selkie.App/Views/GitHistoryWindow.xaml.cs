using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Displays the graph, selected commit and its read-only patch in resizable panes.
/// </summary>
public partial class GitHistoryWindow : Window
{
    internal GitHistoryWindow(Window owner, ProjectHistory history)
    {
        InitializeComponent();
        Owner = owner;
        _history = history;
        DataContext = history;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(Width, MIN_WIDTH);
        MinHeight = Math.Min(Height, MIN_HEIGHT);
        Loaded += async (_, _) => await history.RefreshCommand.ExecuteAsync(null);
        Closed += (_, _) => history.Close();
    }

    private void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == DOUBLE_CLICK) Zoom(sender, e);
        else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Zoom(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private void CopyId(object sender, RoutedEventArgs e)
    {
        if (_history.Selected == null) return;
        try { Clipboard.SetText(_history.Selected.Commit.Id); }
        catch (System.Runtime.InteropServices.COMException) { _history.Status = "Clipboard is busy. Try again."; }
    }

    private void Reveal(object sender, SelectionChangedEventArgs e)
    {
        if (History.SelectedItem != null) History.ScrollIntoView(History.SelectedItem);
    }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.F5) _history.RefreshCommand.Execute(null);
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Search.Focus();
            Search.SelectAll();
        }
        else if (e.Key == Key.Enter && Search.IsKeyboardFocusWithin) _history.NextCommand.Execute(null);
        else return;
        e.Handled = true;
    }

    private const int DOUBLE_CLICK = 2;
    private const int MIN_WIDTH = 920;
    private const int MIN_HEIGHT = 560;
    private readonly ProjectHistory _history;
}
