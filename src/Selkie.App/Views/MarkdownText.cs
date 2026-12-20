using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Selkie.App.Views;

/// <summary>
/// Renders selectable Markdown without navigating links, evaluating HTML or loading remote resources.
/// </summary>
public sealed class MarkdownText : RichTextBox
{
    /// <summary>
    /// Sets up a read-only document that scrolls with the surrounding conversation.
    /// </summary>
    public MarkdownText()
    {
        IsReadOnly = true;
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        Foreground = (Brush)FindResource("Ink");
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Padding = new Thickness(0);
    }

    private void Render(string source)
    {
        var document = new FlowDocument { PagePadding = new Thickness(0) };
        AddBlocks(document.Blocks, Markdown.Parse(source, _pipeline));
        Document = document;
    }

    private void AddBlocks(BlockCollection blocks, ContainerBlock container)
    {
        foreach (var block in container)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, PARAGRAPH_GAP) };
            switch (block)
            {
                case CodeBlock code:
                    paragraph.FontFamily = _mono;
                    paragraph.Background = (Brush)FindResource("ConsoleSurface");
                    paragraph.Inlines.Add(new Run(code.Lines.ToString()));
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
                    if (block is HeadingBlock) paragraph.FontWeight = FontWeights.Bold;
                    AddInlines(paragraph.Inlines, inline);
                    break;
                default:
                    continue;
            }
            blocks.Add(paragraph);
        }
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
                        LinkInline => new Underline(),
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

    public string SourceText
    {
        get => (string)GetValue(SourceTextProperty);
        set => SetValue(SourceTextProperty, value);
    }

    private const int PARAGRAPH_GAP = 6;
    private static readonly FontFamily _mono = new("Consolas");
    private static readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();
    public static readonly DependencyProperty SourceTextProperty = DependencyProperty.Register(nameof(SourceText),
        typeof(string), typeof(MarkdownText), new PropertyMetadata("", (view, e) =>
            ((MarkdownText)view).Render(e.NewValue as string ?? "")));
}
