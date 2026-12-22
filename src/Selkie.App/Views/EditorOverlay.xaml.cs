using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts the editor overlay bindings.
/// </summary>
public partial class EditorOverlay : UserControl
{
    private void ExpandTask(object sender, RoutedEventArgs args)
    {
        if (DataContext is not BoardViewModel { Editor.QuickTask: true } board) return;
        board.Editor.QuickTask = false;
        TaskTitle.Focus();
    }

    private void Discard(object sender, RoutedEventArgs args)
    {
        if (Window.GetWindow(this) is not MainWindow owner ||
            DataContext is not BoardViewModel { Editing: true, Available: true, Editor.EditingTask: true } board) return;
        var editor = board.Editor;
        if (owner.Dialogs.Confirm(owner, "Remove this draft, including its text and attachments? " +
            "This cannot be undone. Saved tasks stay unchanged.", "Discard draft", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No, "Discard draft") == MessageBoxResult.Yes &&
            board.Editor == editor)
            board.DiscardTaskDraftCommand.Execute(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None ||
            DataContext is not BoardViewModel { Editing: true, Available: true } board) return;
        e.Handled = true;
        board.CancelCommand.Execute(null);
    }

    private void SetupProject(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is BoardViewModel board && Window.GetWindow(this) is MainWindow owner)
            owner.Dialogs.Open(new SetupWindow(owner, board));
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
            owner.Dialogs.Open(new DataWindow(owner, board, archive));
    }

    /// <summary>
    /// Loads the view resources and bindings.
    /// </summary>
    public EditorOverlay()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && DataContext is BoardViewModel board)
            {
                var editor = board.Editor;
                Dispatcher.InvokeAsync(() =>
                {
                    if (!IsVisible || board.Editor != editor) return;
                    if (editor.EditingTask) TaskTitle.Focus();
                    else if (editor.EditingProject) ProjectTitle.Focus();
                    else MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                }, System.Windows.Threading.DispatcherPriority.Input);
            }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (DataContext is BoardViewModel { Editing: true, Editor.EditingTask: true } board)
            {
                if (board.Editor.QuickTask && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control &&
                    board.Available && board.SaveCommand.CanExecute(null))
                {
                    e.Handled = true;
                    if (!e.IsRepeat) board.SaveCommand.Execute(null);
                    return;
                }
                ScreenshotPaste.Handle(e, board, false);
            }
        };
    }
}
