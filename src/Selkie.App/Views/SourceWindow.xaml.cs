using System.IO;
using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Search;
using Selkie.App.Hosting;

namespace Selkie.App.Views;

/// <summary>
/// Provides explicit saves, navigation and syntax highlighting for one checkout file.
/// </summary>
public partial class SourceWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal SourceWindow(Window owner, string root, SourceDocument document)
    {
        _root = root;
        _document = document;
        var file = document.FileName;
        InitializeComponent();
        Owner = owner;
        WindowBounds.Fit(this);
        _search = SearchPanel.Install(Editor);
        Editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinitionByExtension(Path.GetExtension(file));
        Editor.TextArea.TextView.LineTransformers.Add(new SourceContrast(Editor));
        Editor.TextArea.Caret.PositionChanged += (_, _) => UpdatePosition();
        Editor.Document.UndoStack.PropertyChanged += (_, _) => UpdateTitle();
        Location.Text = file;
        Location.ToolTip = Path.Combine(root, file);
        Display();
        Closing += (_, e) => e.Cancel = _busy || !CanDiscard();
        Loaded += (_, _) => Editor.Focus();
    }

    private void Display()
    {
        Editor.Text = _document.Text;
        Editor.Document.UndoStack.ClearAll();
        Editor.Document.UndoStack.MarkAsOriginalFile();
        UpdatePosition();
        UpdateTitle();
    }

    private void UpdateTitle()
    {
        SaveButton.IsEnabled = !Editor.Document.UndoStack.IsOriginalFile;
        Title = (SaveButton.IsEnabled ? "* " : "") + _document.FileName + " · Selkie";
        Status.Text = SaveButton.IsEnabled ? "Unsaved changes" : "UTF-8   ·   Ctrl+F Find   ·   Ctrl+G Go to line";
    }

    private void UpdatePosition()
    {
        var caret = Editor.TextArea.Caret;
        CursorPosition.Text = $"Ln {caret.Line:N0}   Col {caret.Column:N0}";
    }

    private bool CanDiscard() => !SaveButton.IsEnabled || Dialogs.Confirm(this, "Discard your unsaved edits?",
        "Source editor", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async void Reload(object sender, RoutedEventArgs e)
    {
        if (_busy || !CanDiscard()) return;
        await EditAsync(async () =>
        {
            _document = await Task.Run(() => new SourceDocument(_root, _document.FileName));
            Display();
        });
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        if (_busy || !SaveButton.IsEnabled) return;
        var text = Editor.Text;
        await EditAsync(async () =>
        {
            await Task.Run(() => _document.Save(text));
            Editor.Document.UndoStack.MarkAsOriginalFile();
            UpdateTitle();
            Status.Text = "Saved to the current checkout.";
        });
    }

    private async Task EditAsync(Func<Task> edit)
    {
        _busy = true;
        IsEnabled = false;
        try { await edit(); }
        catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
        finally { IsEnabled = true; _busy = false; }
    }

    private void Search(object sender, RoutedEventArgs e)
    {
        _search.Open();
        _search.Reactivate();
    }

    private void JumpKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Jump(sender, e);
    }

    private void Jump(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Line.Text, out var line) || line < 1 || line > Editor.LineCount)
        { Status.Text = $"Choose line 1 to {Editor.LineCount}."; return; }
        Editor.CaretOffset = Editor.Document.GetLineByNumber(line).Offset;
        Editor.ScrollToLine(line);
        Editor.Focus();
        UpdateTitle();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        switch (e.Key)
        {
            case Key.S: Save(sender, e); break;
            case Key.G: Line.Focus(); Line.SelectAll(); break;
            case Key.F: Search(sender, e); break;
            default: return;
        }
        e.Handled = true;
    }

    private bool _busy;
    private readonly string _root;
    private readonly SearchPanel _search;
    private SourceDocument _document;
}
