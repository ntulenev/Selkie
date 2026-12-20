using System.Windows.Controls;

namespace Selkie.App.Views;

/// <summary>
/// Hosts the project sidebar bindings.
/// </summary>
public partial class ProjectSidebar : UserControl
{
    /// <summary>
    /// Loads the view resources and bindings.
    /// </summary>
    public ProjectSidebar() => InitializeComponent();

    private void ResetLayout(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.ResetLayout();
}
