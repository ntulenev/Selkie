using System.IO;
using System.Text.RegularExpressions;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Selkie.App.Views;

/// <summary>
/// Renders selectable Markdown with local file previews and no automatic resource loading.
/// </summary>
public sealed class MarkdownText : RichTextBox
{
    /// <summary>
    /// Sets up a read-only document that scrolls with the surrounding conversation.
    /// </summary>
    public MarkdownText()
    {
        Unloaded += (_, _) => _preview?.Cancel();
        IsReadOnly = true;
        IsDocumentEnabled = true;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Foreground = (Brush)FindResource("Ink");
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Padding = new Thickness(0);
    }

    private void Render(string source)
    {
        _preview?.Cancel();
        var document = new FlowDocument { PagePadding = new Thickness(0) };
        if (source.Length > MaxFormattedLength) document.Blocks.Add(new Paragraph(new Run(source)));
        else AddBlocks(document.Blocks, Markdown.Parse(source, _pipeline));
        Document = document;
    }

    private void AddBlocks(BlockCollection blocks, ContainerBlock container)
    {
        foreach (var block in container)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, PARAGRAPH_GAP) };
            switch (block)
            {
                case Markdig.Extensions.Tables.Table table:
                    blocks.Add(RenderTable(table));
                    continue;
                case CodeBlock code:
                    paragraph.FontFamily = _mono;
                    paragraph.Background = (Brush)FindResource("ConsoleSurface");
                    var snippet = code.Lines.ToString();
                    if (code is FencedCodeBlock { Info: "mermaid" })
                    {
                        foreach (var line in snippet.Split('\n').Take(MAX_EDGES))
                        {
                            var nodes = line.Split("-->", StringSplitOptions.TrimEntries);
                            if (nodes.Length < EDGE_ENDPOINTS) continue;
                            var row = new WrapPanel();
                            foreach (var node in nodes)
                            {
                                if (row.Children.Count > 0) row.Children.Add(new TextBlock { Text = "  →  " });
                                row.Children.Add(new Border
                                {
                                    Background = (Brush)FindResource("SelectedProject"), Padding = new Thickness(NODE_PADDING),
                                    CornerRadius = new CornerRadius(NODE_RADIUS), Child = new TextBlock { Text = node.Trim(';') }
                                });
                            }
                            blocks.Add(new BlockUIContainer(row));
                        }
                    }
                    var copy = new Button
                    {
                        Content = "Copy code", FontSize = COPY_SIZE, HorizontalAlignment = HorizontalAlignment.Right
                    };
                    copy.Click += (_, _) =>
                    {
                        try { Clipboard.SetText(snippet); copy.Content = "Copied"; }
                        catch (System.Runtime.InteropServices.COMException) { copy.Content = "Retry copy"; }
                    };
                    blocks.Add(new BlockUIContainer(copy));
                    Highlight(this, paragraph.Inlines, snippet);
                    break;
                case ListBlock items:
                    var list = new System.Windows.Documents.List
                    {
                        MarkerStyle = items.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc
                    };
                    foreach (var item in items.OfType<ListItemBlock>())
                    {
                        var row = new ListItem();
                        AddBlocks(row.Blocks, item);
                        list.ListItems.Add(row);
                    }
                    blocks.Add(list);
                    continue;
                case ContainerBlock nested:
                    AddBlocks(blocks, nested);
                    continue;
                case LeafBlock { Inline: { } inline }:
                    if (block is HeadingBlock heading)
                    {
                        paragraph.FontWeight = FontWeights.Bold;
                        paragraph.FontSize = FontSize * (heading.Level == 1 ? TitleScale : HeadingScale);
                    }
                    AddInlines(paragraph.Inlines, inline);
                    break;
                default:
                    continue;
            }
            blocks.Add(paragraph);
        }
    }

    private Table RenderTable(Markdig.Extensions.Tables.Table source)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, PARAGRAPH_GAP) };
        var rows = new TableRowGroup();
        table.RowGroups.Add(rows);
        foreach (var item in source.OfType<Markdig.Extensions.Tables.TableRow>())
        {
            var row = new TableRow();
            if (item.IsHeader)
            {
                row.FontWeight = FontWeights.SemiBold;
                row.Background = (Brush)FindResource("SelectedProject");
            }
            rows.Rows.Add(row);
            foreach (var part in item.OfType<Markdig.Extensions.Tables.TableCell>())
            {
                var cell = new TableCell
                {
                    BorderBrush = (Brush)FindResource("Line"),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(CellPadding)
                };
                AddBlocks(cell.Blocks, part);
                row.Cells.Add(cell);
            }
        }
        return table;
    }

    private void AddInlines(InlineCollection target, ContainerInline container)
    {
        foreach (var part in container)
        {
            switch (part)
            {
                case LiteralInline literal:
                    target.Add(new Run(literal.Content.ToString()));
                    break;
                case CodeInline code:
                    target.Add(new Run(code.Content)
                        { FontFamily = _mono, Foreground = (Brush)FindResource("Accent") });
                    break;
                case LineBreakInline:
                    target.Add(new LineBreak());
                    break;
                case ContainerInline nested:
                    Span span = part switch
                    {
                        EmphasisInline { DelimiterCount: 1 } => new Italic(),
                        EmphasisInline => new Bold(),
                        LinkInline { IsImage: false, Url: { } path } => FileReference(path),
                        _ => new Span()
                    };
                    AddInlines(span.Inlines, nested);
                    if (part is LinkInline link) span.ToolTip = link.Url;
                    target.Add(span);
                    break;
                default:
                    target.Add(new Run(part.ToString()));
                    break;
            }
        }
    }

    internal static void Highlight(FrameworkElement view, InlineCollection target, string text)
    {
        if (text.Length > MAX_HIGHLIGHT)
        {
            target.Add(new Run(text));
            return;
        }
        var offset = 0;
        foreach (Match match in _syntax.Matches(text))
        {
            if (match.Index > offset) target.Add(new Run(text[offset..match.Index]));
            var brush = match.Groups["comment"].Success ? "Muted" :
                match.Groups["literal"].Success ? "RequestText" : "Accent";
            target.Add(new Run(match.Value) { Foreground = (Brush)view.FindResource(brush) });
            offset = match.Index + match.Length;
        }
        if (offset < text.Length) target.Add(new Run(text[offset..]));
    }

    private void OpenWebsite(Uri address)
    {
        var owner = Window.GetWindow(this);
        if (owner == null || !owner.IsVisible) return;
        var dialogs = owner is MainWindow main ? main.Dialogs : new DesktopDialogs();
        if (dialogs.Confirm(owner, $"Open this address in your default browser?\n\n{address.AbsoluteUri}",
            "Open web link", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No,
            "Open in browser") != MessageBoxResult.Yes) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(address.AbsoluteUri)
                { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            DesktopDialogs.Notify(error.Message, "Open web link", owner);
        }
    }

    private Span FileReference(string path)
    {
        if (path.Length == 0 || path.StartsWith('#')) return new Underline();
        if (Uri.TryCreate(path, UriKind.Absolute, out var address))
        {
            if ((address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp) ||
                address.UserInfo.Length != 0 || address.Host.Length == 0) return new Underline();
            var web = new Hyperlink { Foreground = (Brush)FindResource("Accent") };
            web.Click += (_, _) => OpenWebsite(address);
            return web;
        }
        if (path.Contains(':') || path.StartsWith('/') || path.StartsWith('\\')) return new Underline();
        var link = new Hyperlink
        {
            Cursor = System.Windows.Input.Cursors.Hand, Foreground = (Brush)FindResource("Accent"), ToolTip = path
        };
        link.Click += async (_, _) =>
        {
            var owner = Window.GetWindow(this);
            if (owner?.DataContext is not BoardViewModel { Selected: { } task, Project: { } project }) return;
            _preview?.Cancel();
            using var request = new CancellationTokenSource();
            _preview = request;
            try
            {
                var (file, text) = await Task.Run(() =>
                    LocalReference.Read(GitWorkspace.Location(project, task), path, request.Token), request.Token);
                if (request.IsCancellationRequested || !Current()) return;
                var content = new TextBox
                {
                    IsReadOnly = true, Text = text, FontFamily = _mono,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                };
                new Window
                {
                    Owner = owner, Title = file, Width = PREVIEW_WIDTH, Height = PREVIEW_HEIGHT, Content = content,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                }.ShowDialog();
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException
                or NotSupportedException)
            {
                if (!request.IsCancellationRequested && Current())
                    DesktopDialogs.Notify(error.Message, "File preview", owner);
            }
            finally
            {
                if (_preview == request) _preview = null;
            }

            bool Current() => IsLoaded && owner.IsVisible && Window.GetWindow(this) == owner &&
                owner.DataContext is BoardViewModel board && board.Selected?.Id == task.Id &&
                board.Project?.Id == project.Id && link.Parent != null;
        };
        return link;
    }

    public string SourceText
    {
        get => (string)GetValue(SourceTextProperty);
        set => SetValue(SourceTextProperty, value);
    }

    private const int MaxFormattedLength = 128 * 1024;
    private const double TitleScale = 1.3;
    private const double HeadingScale = 1.12;
    private const int CellPadding = 5;
    private const int EDGE_ENDPOINTS = 2;
    private const int NODE_PADDING = 6;
    private const int NODE_RADIUS = 4;
    private const int MAX_EDGES = 40;
    private const int COPY_SIZE = 12;
    private const int PREVIEW_WIDTH = 900;
    private const int PREVIEW_HEIGHT = 600;
    private const int MAX_HIGHLIGHT = 32768;
    private static readonly Regex _syntax = new(
        """(?<comment>//[^\n]*|#[^\n]*)|(?<literal>"[^"\n]*"|'[^'\n]*'|\b\d+\b)|""" +
        @"\b(class|using|import|from|def|return|var|const|let|public|private|internal|static|async|await|new|" +
        @"string|int|bool|void|if|else|for|while|function|true|false|null|SELECT|WHERE|FROM|CREATE|INDEX|ON)\b",
        RegexOptions.NonBacktracking);
    private const int PARAGRAPH_GAP = 6;
    private static readonly FontFamily _mono = new("Consolas");
    private static readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder().UsePipeTables().DisableHtml().Build();
    public static readonly DependencyProperty SourceTextProperty = DependencyProperty.Register(nameof(SourceText),
        typeof(string), typeof(MarkdownText), new PropertyMetadata("", (view, e) =>
            ((MarkdownText)view).Render(e.NewValue as string ?? "")));
    private CancellationTokenSource? _preview;
}
