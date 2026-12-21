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

    private void Filter(object sender, TextChangedEventArgs e)
    {
        CancelSearch();
        ShowLocal();
    }

    private void CancelSearch()
    {
        ++_request;
        _search?.Cancel();
        _search = null;
    }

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
        var active = board.Project;
        var sourceOnly = active != null && query.StartsWith('#') && query.Length > 1;
        CancelSearch();
        var request = _request;
        using var search = new CancellationTokenSource();
        _search = search;
        var token = search.Token;
        Status.Text = "Searching…";
        Results.ItemsSource = null;
        bool Current() => request == _request && IsVisible && entries == _entries &&
            Query.Text.Trim() == query && active == board.Project;
        try
        {
            var rows = new List<PaletteEntry>();
            if (!sourceOnly)
            {
                board.Search.Query = query;
                await board.Search.FindCommand.ExecuteAsync(null);
                token.ThrowIfCancellationRequested();
                rows.AddRange(board.Search.Matches.Select(match => new PaletteEntry(match.Item.Title, match.Project.Name,
                    () => board.PickMatchCommand.Execute(match))));
                if (active != null)
                {
                    var ideas = await board.SearchIdeasAsync(query);
                    rows.AddRange(ideas.Select(i => new PaletteEntry(i.Draft.Title, "Conversation",
                        () => board.OpenIdea(i))));
                }
            }
            if (active != null)
            {
                var root = active.Path.Value;
                var term = sourceOnly ? query[1..].Trim() : query;
                var files = await Task.Run(() => FindCode(root, term, token), token);
                rows.AddRange(files.Select(file => new PaletteEntry(file, "Source", () => OpenCode(root, file))));
            }
            await Dispatcher.InvokeAsync(() =>
            {
                if (!Current()) return;
                Show(rows.ToArray(), sourceOnly ? "Current project · first 60 matching files" :
                    $"{rows.Count} results · tasks, logs, conversations and code");
                Query.Focus();
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (Current()) Status.Text = ex.GetBaseException().Message;
            });
        }
        finally { Interlocked.CompareExchange(ref _search, null, search); }
    }

    internal static string[] FindCode(string root, string query, CancellationToken token)
    {
        if (!System.IO.Directory.Exists(root)) return [];
        const int fileLimit = 1200;
        const int resultLimit = 60;
        var sources = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".cs", ".xaml", ".csproj", ".razor", ".ts", ".js", ".css", ".md", ".rs", ".py", ".go",
                ".java", ".kt", ".tsx", ".jsx", ".mjs", ".cjs" };
        return Hosting.CheckoutFiles.Files(root, token).Where(f => sources.Contains(System.IO.Path.GetExtension(f)))
            .Take(fileLimit).Where(file =>
            {
                token.ThrowIfCancellationRequested();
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
        CancelSearch();
        Visibility = Visibility.Collapsed;
        Results.ItemsSource = null;
        _entries = [];
        if (_returnFocus != null) Keyboard.Focus(_returnFocus);
        _returnFocus = null;
    }

    private CancellationTokenSource? _search;
    private int _request;
    private IReadOnlyList<PaletteEntry> _entries = [];
    private IInputElement? _returnFocus;
}
