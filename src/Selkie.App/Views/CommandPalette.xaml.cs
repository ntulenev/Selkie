using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Filters local actions immediately and searches persisted logs only on explicit request.
/// </summary>
public partial class CommandPalette : UserControl
{
    /// <summary>
    /// Initializes the searchable list and keyboard controls.
    /// </summary>
    public CommandPalette() => InitializeComponent();

    internal void Open(IReadOnlyList<PaletteEntry> entries)
    {
        _returnFocus = Keyboard.FocusedElement;
        _entries = entries;
        Visibility = Visibility.Visible;
        Query.Clear();
        ShowLocal();
        UpdateLayout();
        Query.Focus();
    }

    private void Filter(object sender, TextChangedEventArgs e) => ShowLocal();

    private void ShowLocal()
    {
        var query = Query.Text.Trim();
        var rows = _entries.Where(entry => entry.Label.Contains(query, StringComparison.OrdinalIgnoreCase));
        Show(rows.ToArray(), "↑ ↓   Select     Enter   Open");
    }

    private void Show(PaletteEntry[] rows, string status)
    {
        Results.ItemsSource = rows;
        Status.Text = rows.Length == 0 ? "No matches" : status;
        if (rows.Length == 0) return;
        Results.SelectedIndex = 0;
        Results.ScrollIntoView(rows[0]);
    }

    private async void SearchAll(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel board || board.Search.FindCommand.IsRunning) return;
        var query = Query.Text.Trim();
        if (query.Length == 0) return;
        var entries = _entries;
        Status.Text = "Searching…";
        if (query.StartsWith('#') && query.Length > 1 && board.Project is { } project)
        {
            var root = project.Path.Value;
            try
            {
                var files = await Task.Run(() => FindCode(root, query[1..].Trim()));
                if (!IsVisible || entries != _entries || Query.Text.Trim() != query) return;
                Show(files.Select(file => new PaletteEntry(file, "Source", () => OpenCode(root, file))).ToArray(),
                    "Current project · first 60 matching files");
            }
            catch (Exception ex) { Status.Text = ex.GetBaseException().Message; }
            return;
        }
        board.Search.Query = query;
        await board.Search.FindCommand.ExecuteAsync(null);
        if (!IsVisible || entries != _entries || Query.Text.Trim() != query) return;
        var rows = board.Search.Matches.Select(match => new PaletteEntry(match.Item.Title, match.Project.Name,
            () => board.PickMatchCommand.Execute(match))).ToList();
        if (board.Project is { } active)
        {
            try
            {
                var ideas = await board.SearchIdeasAsync(query);
                var files = await Task.Run(() => FindCode(active.Path.Value, query));
                if (!IsVisible || entries != _entries || Query.Text.Trim() != query || board.Project != active) return;
                rows.AddRange(ideas.Select(i => new PaletteEntry(i.Draft.Title, "Conversation", () => board.OpenIdea(i))));
                rows.AddRange(files.Select(file => new PaletteEntry(file, "Source", () => OpenCode(active.Path.Value, file))));
            }
            catch (Exception ex) { Status.Text = ex.GetBaseException().Message; return; }
        }
        Show(rows.ToArray(), $"{rows.Count} results · tasks, logs, conversations and code");
        Query.Focus();
    }

    private static string[] FindCode(string root, string query)
    {
        const int fileLimit = 1200;
        const int resultLimit = 60;
        var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".cs", ".xaml", ".csproj", ".razor", ".ts", ".js", ".css", ".md", ".rs", ".py", ".go",
                ".java", ".kt", ".tsx", ".jsx", ".mjs", ".cjs" };
        return Hosting.CheckoutFiles.Files(root).Where(f => sources.Contains(System.IO.Path.GetExtension(f)))
            .Take(fileLimit).Where(file =>
            {
                try { return StudioWindow.ReadSource(root, file).Contains(query, StringComparison.OrdinalIgnoreCase); }
                catch (Exception ex) when (ex is System.IO.IOException or ArgumentException or
                    UnauthorizedAccessException or InvalidOperationException or System.IO.InvalidDataException)
                { return false; }
            }).Take(resultLimit).ToArray();
    }

    private void OpenCode(string root, string file)
    {
        try
        {
            const int viewerWidth = 850;
            const int viewerHeight = 620;
            var source = new TextBox { Text = StudioWindow.ReadSource(root, file), IsReadOnly = true,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            new Window { Owner = Window.GetWindow(this), Content = source, Width = viewerWidth, Height = viewerHeight,
                Title = file, WindowStartupLocation = WindowStartupLocation.CenterOwner }.Show();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Source unavailable"); }
    }

    private void Navigate(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.OriginalSource is Button && Keyboard.Modifiers == ModifierKeys.None)
            return;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape:
                Dismiss(this, e);
                break;
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Control || Results.Items.Count == 0:
                SearchAll(this, e);
                break;
            case Key.Enter:
                if (Results.SelectedItem is PaletteEntry row) Run(row);
                break;
            case Key.Down or Key.Up when Results.Items.Count > 0:
                var delta = e.Key == Key.Down ? 1 : -1;
                Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + delta, 0, Results.Items.Count - 1);
                Results.ScrollIntoView(Results.SelectedItem);
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    private void Choose(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PaletteEntry row }) Run(row);
    }

    private void Run(PaletteEntry row)
    {
        Dismiss(this, new RoutedEventArgs());
        row.Invoke();
    }

    private void Dismiss(object sender, RoutedEventArgs e)
    {
        Visibility = Visibility.Collapsed;
        Results.ItemsSource = null;
        _entries = [];
        if (_returnFocus != null) Keyboard.Focus(_returnFocus);
        _returnFocus = null;
    }

    private IReadOnlyList<PaletteEntry> _entries = [];
    private IInputElement? _returnFocus;
}
