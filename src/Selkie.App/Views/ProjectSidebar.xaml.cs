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

    private void NewIdea(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.Ideas(sender, e);

    private void Planning(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.Plans(sender, e);

    private void RunProject(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.OpenStudio(sender, e);

    private void Workspace(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.Workspace(sender, e);

    private void Memory(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.OpenMemory();

    private void Activity(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.OpenActivity();

    private void History(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.OpenHistory();

    internal void OpenTools(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is Presentation.ViewModels.BoardViewModel { Project: not null } board &&
            System.Windows.Window.GetWindow(this) is MainWindow { Probe: { } probe } owner)
            owner.Dialogs.Open(new ProjectTools(owner, board, probe));
    }

    internal void OpenAgents(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is Presentation.ViewModels.BoardViewModel board &&
            System.Windows.Window.GetWindow(this) is MainWindow owner)
            owner.Dialogs.Open(new AgentsWindow(owner, board.EditAgents()));
    }

    internal void OpenDesigner(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is Presentation.ViewModels.BoardViewModel board &&
            System.Windows.Window.GetWindow(this) is MainWindow owner)
            owner.Dialogs.Open(new DesignerWindow(owner, board));
    }

    private void ResetLayout(object sender, System.Windows.RoutedEventArgs e) =>
        (System.Windows.Window.GetWindow(this) as MainWindow)?.ResetLayout();
}
