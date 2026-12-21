using System.Windows.Controls;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts the editor overlay bindings.
/// </summary>
public partial class EditorOverlay : UserControl
{
    private void SetupProject(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel board)
            new SetupWindow(System.Windows.Window.GetWindow(this), board).ShowDialog();
    }

    private void EditLanguages(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Editor: { } editor }) return;
        var dialog = new LanguageWindow(System.Windows.Window.GetWindow(this), editor);
        if (dialog.ShowDialog() == true) editor.Languages = dialog.Result;
    }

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
