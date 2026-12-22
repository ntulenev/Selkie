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
        var pinned = DataContext is BoardViewModel { Workspace.LogPinned: true };
        if (pinned && LogTab.IsChecked == true)
        {
            // Unchecking the log tab calls RestoreSplit with the new selection.
            SummaryTab.IsChecked = true;
            return;
        }
        var logOnly = LogTab.IsChecked == true;
        var pinning = pinned && Divider.Visibility != Visibility.Visible && LogPanel.IsVisible;
        var anchor = pinning && !LiveOutput.AtEnd(Output) ? FirstCharacter() : -1;
        var ratio = Math.Clamp(share, MIN_SHARE, 1 - MIN_SHARE);
        DetailColumn.MinWidth = pinned ? MIN_DETAILS : 0;
        OutputColumn.MinWidth = pinned ? MIN_LOG : 0;
        DetailColumn.Width = new GridLength(logOnly ? 0 : pinned ? ratio : 1, GridUnitType.Star);
        OutputColumn.Width = new GridLength(logOnly ? 1 : pinned ? 1 - ratio : 0, GridUnitType.Star);
        Details.Visibility = logOnly ? Visibility.Collapsed : Visibility.Visible;
        Details.Margin = pinned ? new Thickness(0, 0, SPLIT_GAP, 0) : default;
        Divider.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        var revealingLog = LogPanel.Visibility != Visibility.Visible && (pinned || logOnly);
        LogPanel.Visibility = pinned || logOnly ? Visibility.Visible : Visibility.Collapsed;
        ExpandTask.Visibility = Details.Visibility;
        if (revealingLog || pinning)
            Dispatcher.InvokeAsync(() => RestoreLog(anchor), System.Windows.Threading.DispatcherPriority.Loaded);
        LogTab.Visibility = pinned ? Visibility.Collapsed : Visibility.Visible;
        Pin.Content = pinned ? "Unpin log" : "Pin log";
        Pin.ToolTip = pinned ? "Return the log to its tab" : "Keep the execution log beside this task";
    }

    private int FirstCharacter()
    {
        var line = Output.GetFirstVisibleLineIndex();
        return line < 0 ? -1 : Output.GetCharacterIndexFromLineIndex(line);
    }

    private void RestoreLog(int anchor)
    {
        if (!Output.IsVisible || Output.SelectionLength != 0 || SmoothScroll.IsMoving) return;
        // Pinning changes line wrapping. Resolve the visible character against the new width.
        if (anchor < 0 || anchor >= Output.Text.Length) Output.ScrollToEnd();
        else
        {
            var line = Output.GetLineIndexFromCharacterIndex(anchor);
            if (line >= 0) Output.ScrollToLine(line);
        }
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel board) return;
        board.Workspace.LogPinned = !board.Workspace.LogPinned;
        RestoreSplit(board.Workspace.DetailsShare);
        board.SaveLayout();
    }

    private void SelectTask(object sender, System.Windows.Data.DataTransferEventArgs e)
    {
        if (e.TargetObject != sender || e.Property != TagProperty || sender is not FrameworkElement pane ||
            Equals(_selection, pane.Tag)) return;
        _selection = pane.Tag;
        SummaryTab.IsChecked = true;
        SummaryPanel.ScrollToTop();
    }

    private void ChangeTab(object sender, RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel board) RestoreSplit(board.Workspace.DetailsShare);
    }

    private void InspectGraph(object sender, RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel { Selected.Workflow.Graph: not null } board)
            Dialogs.Open(new DesignerWindow(Window.GetWindow(this), board, true));
    }

    internal DesktopDialogs Dialogs { get; set; } = new();

    private async void ChangeAccess(object sender, RoutedEventArgs args)
    {
        if (DataContext is not BoardViewModel { Access: { CanChange: true } access } board) return;
        if (Dialogs.Confirm(Window.GetWindow(this), access.Confirmation, "Task access", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No, access.ActionLabel) == MessageBoxResult.Yes)
            await board.ChangeAccessAsync(access);
    }

    private void OpenConversation(object sender, RoutedEventArgs e)
    {
        var reader = new TaskReader(Window.GetWindow(this), showLog: false);
        reader.ChatTab.IsChecked = true;
        Dialogs.Open(reader);
    }

    private void ExpandDetails(object sender, RoutedEventArgs e)
    {
        var reader = new TaskReader(Window.GetWindow(this), showLog: false);
        if (ConversationTab.IsChecked == true) reader.ChatTab.IsChecked = true;
        if (ChangesTab.IsChecked == true) reader.ChangesTab.IsChecked = true;
        Dialogs.Open(reader);
    }

    private void ExpandLog(object sender, RoutedEventArgs e) =>
        Dialogs.Open(new TaskReader(Window.GetWindow(this), showLog: true));

    private object? _selection;
    private const double MIN_DETAILS = 340;
    private const double MIN_LOG = 300;
    private const double SPLIT_GAP = 18;
    private const double MIN_SHARE = 0.1;
}
