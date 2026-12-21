using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;

namespace Selkie.App.Views;

/// <summary>
/// Adjusts low-contrast syntax colors on the visible lines without changing shared language definitions.
/// </summary>
/// <param name="editor">
/// The editor whose current background determines the contrast target.
/// </param>
internal sealed class SourceContrast(TextEditor editor) : IVisualLineTransformer
{
    /// <inheritdoc/>
    public void Transform(ITextRunConstructionContext context, IList<VisualLineElement> elements)
    {
        if (editor.Background is not SolidColorBrush surface) return;
        foreach (var element in elements)
        {
            var run = element.TextRunProperties;
            if (run.ForegroundBrush is not SolidColorBrush foreground) continue;
            var background = run.BackgroundBrush as SolidColorBrush ?? surface;
            var pair = (foreground.Color, background.Color);
            if (!_palette.TryGetValue(pair, out var readable))
            {
                readable = Adjust(foreground, background.Color);
                _palette[pair] = readable;
            }
            if (readable != foreground) run.SetForegroundBrush(readable);
        }
    }

    private static SolidColorBrush Adjust(SolidColorBrush brush, Color background)
    {
        var ink = brush.Color;
        var paper = Luminance(background);
        var light = Luminance(ink);
        if (Math.Max(light, paper) + FLARE >= MIN_RATIO * (Math.Min(light, paper) + FLARE)) return brush;
        var white = (1 + FLARE) / (paper + FLARE) >= MIN_RATIO;
        var end = white ? 1f : 0f;
        var goal = white ? (paper + FLARE) * TARGET_RATIO - FLARE : (paper + FLARE) / TARGET_RATIO - FLARE;
        var amount = Math.Clamp((goal - light) / (end - light), 0, 1);
        var result = new SolidColorBrush(Color.FromScRgb(1, Mix(ink.ScR), Mix(ink.ScG), Mix(ink.ScB)));
        result.Freeze();
        return result;

        float Mix(float channel) => channel + (end - channel) * amount;
    }

    private static float Luminance(Color color) => RED * color.ScR + GREEN * color.ScG + BLUE * color.ScB;

    private const float RED = 0.2126f;
    private const float GREEN = 0.7152f;
    private const float BLUE = 0.0722f;
    private const float FLARE = 0.05f;
    private const float MIN_RATIO = 4.5f;
    private const float TARGET_RATIO = 5.2f;
    private readonly Dictionary<(Color, Color), SolidColorBrush> _palette = new();
}
