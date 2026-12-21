using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Edits project memory in a resizable dialog and confirms before discarding a changed draft.
/// </summary>
public partial class MemoryWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal MemoryWindow(Window owner, MemoryEditor editor)
    {
        InitializeComponent();
        Owner = owner;
        _editor = editor;
        DataContext = editor;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        MinWidth = Math.Min(Width, MIN_WIDTH);
        MinHeight = Math.Min(Height, MIN_HEIGHT);
        Closing += CheckDraft;
    }

    private void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) Save(this, e);
        else return;
        e.Handled = true;
    }

    private void RemoveNote(object sender, RoutedEventArgs e)
    {
        if (Dialogs.Confirm(this, $"Remove {_editor.EntryName} from the shared local library?", "Remove note",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            _editor.RemoveNoteCommand.Execute(null);
    }

    private void Add(object sender, RoutedEventArgs e)
    {
        _editor.AddDecisionCommand.Execute(null);
        Log.ScrollToTop();
    }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (_editor.Busy || _saved) return;
        if (_editor.Changed && !await _editor.SaveAsync()) return;
        _saved = true;
        Close();
    }

    private void CheckDraft(object? sender, CancelEventArgs args)
    {
        if (_saved) return;
        if (_editor.Busy)
        {
            _editor.PreviewCommand.Cancel();
            args.Cancel = true;
            return;
        }
        args.Cancel = _editor.Changed && Dialogs.Confirm(this, "Discard unsaved memory changes?",
            "Project memory", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            != MessageBoxResult.Yes;
    }

    private const int MIN_WIDTH = 900;
    private const int MIN_HEIGHT = 590;
    private readonly MemoryEditor _editor;
    private bool _saved;
}
