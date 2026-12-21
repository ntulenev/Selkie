using System.Windows;
using System.Windows.Input;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts the local profile and workflow editor without interrupting the scheduler.
/// </summary>
public partial class AgentsWindow : Window
{
    /// <summary>
    /// Sizes the editor to the available work area.
    /// </summary>
    /// <param name="owner">
    /// Parent board.
    /// </param>
    /// <param name="editor">
    /// Private library draft.
    /// </param>
    public AgentsWindow(Window owner, AgentsEditor editor)
    {
        InitializeComponent();
        Owner = owner;
        DataContext = editor;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Loaded += (_, _) => editor.RefreshCommand.Execute(null);
        Closed += (_, _) => editor.RefreshCommand.Cancel();
    }

    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        IsEnabled = false;
        try { if (await ((AgentsEditor)DataContext).SaveAsync()) Close(); }
        finally { IsEnabled = true; }
    }
}
