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

    private void FollowLog(object sender, TextChangedEventArgs e)
    {
        var box = (TextBox)sender;
        if (!box.IsKeyboardFocusWithin) box.ScrollToEnd();
    }
}
