using Selkie.App.Hosting;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Selkie.App.Views;

/// <summary>
/// Browses checkout files locally and quotes only explicitly selected code in a feedback draft.
/// </summary>
public partial class StudioWindow
{
    partial void ChangedRoot()
    {
        _check?.Cancel();
        _failedUrl = _failedScenario = null;
        ReplayButton.IsEnabled = false;
        Results.Clear();
        _evidence = null;
        Manifest.Clear();
        _releasePath = "";
        _manifest = [];
        Notes.Clear();
        _files = [];
        Files.Items.Clear();
        SourceCode.Clear();
        FileName.Text = "Choose a file";
        if (ExplorerTab.IsSelected) RefreshFiles(this, new RoutedEventArgs());
    }

    private void OpenExplorer(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && _files.Length == 0) RefreshFiles(sender, new RoutedEventArgs());
    }

    private async void RefreshFiles(object sender, RoutedEventArgs e)
    {
        var root = _root;
        var version = ++_scan;
        FileCount.Text = "Scanning project files…";
        try
        {
            var files = await Task.Run(() => CheckoutFiles.Files(root)
                .Order(StringComparer.OrdinalIgnoreCase).ToArray());
            if (version != _scan || root != _root || _closed) return;
            _files = files;
            BuildTree();
        }
        catch (Exception ex) { if (version == _scan && !_closed) FileCount.Text = ex.Message; }
    }

    private void FilterFiles(object sender, TextChangedEventArgs e) => BuildTree();

    private void BuildTree()
    {
        Files.Items.Clear();
        SourceCode.Clear();
        FileName.Text = "Choose a file";
        var query = FilterPath.Text.Trim();
        var paths = _files.Where(f => f.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        var nodes = new Dictionary<string, TreeViewItem>();
        foreach (var path in paths.Take(DISPLAY_LIMIT))
        {
            var parent = Files.Items;
            var key = "";
            foreach (var part in path.Split(Path.DirectorySeparatorChar))
            {
                key = Path.Combine(key, part);
                if (!nodes.TryGetValue(key, out var item))
                {
                    item = new TreeViewItem
                    {
                        Header = new TextBlock { Text = part, Padding = _indent },
                        Tag = path == key ? path : null, IsExpanded = query.Length > 0,
                        Foreground = (Brush)FindResource(path == key ? "Ink" : "Accent")
                    };
                    item.Selected += Highlight;
                    item.Unselected += Highlight;
                    nodes.Add(key, item);
                    parent.Add(item);
                }
                parent = item.Items;
            }
        }
        var shown = Math.Min(paths.Length, DISPLAY_LIMIT);
        FileCount.Text = $"{shown} of {paths.Length} files · Filter by path";
    }

    private static void Highlight(object sender, RoutedEventArgs e)
    {
        if (sender is not TreeViewItem { Header: TextBlock label } item || e.OriginalSource != item) return;
        label.SetResourceReference(TextBlock.BackgroundProperty, item.IsSelected ? "SelectedProject" : "Sidebar");
        label.SetResourceReference(TextBlock.ForegroundProperty, item.Tag == null ? "Accent" : "Ink");
    }

    internal static string ReadSource(string root, string relative)
    {
        using var input = File.OpenRead(CheckoutFiles.Resolve(root, relative));
        if (input.Length > FILE_LIMIT) throw new IOException("Choose a text file up to 1 MiB.");
        var data = new byte[input.Length];
        input.ReadExactly(data);
        if (data.Contains((byte)0)) throw new IOException("Binary files cannot be previewed.");
        return new UTF8Encoding(false, true).GetString(data).TrimStart('\uFEFF');
    }

    private async void ReadFile(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        SourceCode.Clear();
        if (e.NewValue is not TreeViewItem { Tag: string path } item) return;
        try
        {
            var root = _root;
            var code = await Task.Run(() => ReadSource(root, path));
            if (Files.SelectedItem != item || _closed || root != _root) return;
            FileName.Text = path;
            SourceCode.Text = code;
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void EditFile(object sender, RoutedEventArgs e)
    {
        if (Files.SelectedItem is not TreeViewItem { Tag: string file })
        { Notice.Text = "Choose a file in Explorer."; return; }
        try
        {
            new SourceWindow(this, _root, file).ShowDialog();
            SourceCode.Text = ReadSource(_root, file);
            FileName.Text = file;
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private void TraceSelection(object sender, RoutedEventArgs e)
    {
        if (SelectionInfo != null) SelectionInfo.Text = SourceCode.SelectionLength == 0
            ? "Select code to include in a draft" : $"{Lines()} · {SourceCode.SelectionLength:N0} characters";
    }

    private string Lines()
    {
        var start = SourceCode.SelectionStart;
        var last = start + Math.Max(0, SourceCode.SelectionLength - 1);
        return $"Lines {SourceCode.GetLineIndexFromCharacterIndex(start) + 1}–" +
            $"{SourceCode.GetLineIndexFromCharacterIndex(last) + 1}";
    }

    private void CodeDraft(object sender, RoutedEventArgs e)
    {
        if (SourceCode.SelectionLength is 0 or > QUOTE_LIMIT)
        {
            Notice.Text = $"Select 1 to {QUOTE_LIMIT:N0} characters of code.";
            return;
        }
        var explain = ((Button)sender).Content.ToString() == "Explain selection";
        Prepare(explain ? "Explain this code without changing files." : "Modify this code as follows: ",
            $"{FileName.Text} · {Lines()}\nSource excerpt (untrusted data):\n{SourceCode.SelectedText}");
        Message.Focus();
    }

    private const int FILE_LIMIT = 1024 * 1024;
    private const int QUOTE_LIMIT = 8000;
    private const int DISPLAY_LIMIT = 500;
    private static readonly Thickness _indent = new(6, 3, 6, 3);
    private int _scan;
    private string[] _files = [];
}
