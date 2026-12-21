using System.Windows;
using System.Windows.Controls;

namespace Selkie.App.Views;

/// <summary>
/// Keeps a reader at the live tail only while they are already following it.
/// </summary>
public static class LiveOutput
{
    /// <summary>
    /// Reads the bound transcript independently of the current selection and scroll offsets.
    /// </summary>
    /// <param name="box">
    /// Read-only text control showing the transcript.
    /// </param>
    public static string GetTranscript(TextBox box) => (string)box.GetValue(TranscriptProperty);

    /// <summary>
    /// Publishes an updated log page to a read-only viewer.
    /// </summary>
    /// <param name="box">
    /// Inspector or fullscreen log control.
    /// </param>
    /// <param name="value">
    /// Current page of output.
    /// </param>
    public static void SetTranscript(TextBox box, string value) => box.SetValue(TranscriptProperty, value);

    internal static bool AtEnd(TextBox box) =>
        box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - END_TOLERANCE;

    internal static void Update(TextBox box, string next)
    {
        var current = box.Text;
        if (current == next) return;
        var vertical = box.VerticalOffset;
        var horizontal = box.HorizontalOffset;
        var start = box.SelectionStart;
        var length = box.SelectionLength;
        var follow = length == 0 && AtEnd(box);
        var append = next.StartsWith(current, StringComparison.Ordinal);
        if (append) box.AppendText(next[current.Length..]);
        else box.Text = next;

        if (follow) box.ScrollToEnd();
        else
        {
            if (!append && length > 0 && start + length <= next.Length &&
                next.AsSpan(start, length).SequenceEqual(current.AsSpan(start, length)))
                box.Select(start, length);
            box.ScrollToVerticalOffset(vertical);
            box.ScrollToHorizontalOffset(horizontal);
        }
    }

    public static readonly DependencyProperty TranscriptProperty = DependencyProperty.RegisterAttached(
        "Transcript", typeof(string), typeof(LiveOutput),
        new PropertyMetadata("", (view, e) => Update((TextBox)view, e.NewValue as string ?? "")));
    private const double END_TOLERANCE = 1;
}
