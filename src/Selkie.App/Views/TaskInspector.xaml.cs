using System.Windows;
using System.Windows.Controls;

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
        if (!box.IsKeyboardFocusWithin) box.ScrollToEnd();
    }
}
