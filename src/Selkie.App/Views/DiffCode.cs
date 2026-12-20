using System.Windows;
using System.Windows.Controls;

namespace Selkie.App.Views;

/// <summary>
/// Reuses the Markdown code palette when virtualized diff rows scroll into view.
/// </summary>
public sealed class DiffCode : TextBlock
{
    private void Render(string code)
    {
        Inlines.Clear();
        MarkdownText.Highlight(this, Inlines, code);
    }

    public string Code
    {
        get => (string)GetValue(CodeProperty);
        set => SetValue(CodeProperty, value);
    }

    public static readonly DependencyProperty CodeProperty = DependencyProperty.Register(nameof(Code),
        typeof(string), typeof(DiffCode), new PropertyMetadata("", (view, e) =>
            ((DiffCode)view).Render(e.NewValue as string ?? "")));
}
