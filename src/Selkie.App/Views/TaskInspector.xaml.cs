using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts the task inspector bindings.
/// </summary>
public partial class TaskInspector : UserControl
{
    /// <summary>
    /// Loads the view resources and bindings.
    /// </summary>
    public TaskInspector() => InitializeComponent();

    private void RememberSplit(object sender, DragCompletedEventArgs e)
    {
        if (DataContext is not BoardViewModel board) return;
        var width = DetailColumn.ActualWidth + OutputColumn.ActualWidth;
        if (width <= 0) return;
        board.Workspace.DetailsShare = DetailColumn.ActualWidth / width;
        board.SaveLayout();
    }

    internal void RestoreSplit(double share)
    {
        var ratio = Math.Clamp(share, MIN_SHARE, 1 - MIN_SHARE);
        DetailColumn.Width = new GridLength(ratio, GridUnitType.Star);
        OutputColumn.Width = new GridLength(1 - ratio, GridUnitType.Star);
    }

    private void InspectGraph(object sender, RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel { Selected.Workflow.Graph: not null } board)
            new DesignerWindow(Window.GetWindow(this), board, true).ShowDialog();
    }

    private void OpenConversation(object sender, RoutedEventArgs e)
    {
        var reader = new TaskReader(Window.GetWindow(this), showLog: false);
        reader.ChatTab.IsChecked = true;
        reader.ShowDialog();
    }

    private void ExpandDetails(object sender, RoutedEventArgs e) =>
        new TaskReader(Window.GetWindow(this), showLog: false).ShowDialog();

    private void ExpandLog(object sender, RoutedEventArgs e) =>
        new TaskReader(Window.GetWindow(this), showLog: true).ShowDialog();

    private void FollowLog(object sender, TextChangedEventArgs e)
    {
        var box = (TextBox)sender;
        if (box.SelectionLength == 0 && box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight)
            box.ScrollToEnd();
    }

    private const double MIN_SHARE = 0.1;
}
