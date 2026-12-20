using System.Windows.Controls;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts the editor overlay bindings.
/// </summary>
public partial class EditorOverlay : UserControl
{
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
