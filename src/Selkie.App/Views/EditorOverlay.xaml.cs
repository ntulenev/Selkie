using System.Windows.Controls;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts the editor overlay bindings.
/// </summary>
public partial class EditorOverlay : UserControl
{
    private void OpenData(object sender, System.Windows.RoutedEventArgs e)
    {
        if (System.Windows.Window.GetWindow(this) is MainWindow { Archive: { } archive } owner &&
            DataContext is BoardViewModel board)
            new DataWindow(owner, board, archive).ShowDialog();
    }

    /// <summary>
    /// Loads the view resources and bindings.
    /// </summary>
    public EditorOverlay()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) =>
        {
            if (DataContext is BoardViewModel { Editing: true, Editor.EditingTask: true } board)
                ScreenshotPaste.Handle(e, board, false);
        };
    }
}
