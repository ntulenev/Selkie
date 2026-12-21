using System.Windows;
using System.Windows.Controls;
using Selkie.Presentation.ViewModels;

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
    public static LogSnapshot? GetTranscript(TextBox box) => (LogSnapshot?)box.GetValue(TranscriptProperty);

    /// <summary>
    /// Publishes an updated log page to a read-only viewer.
    /// </summary>
    /// <param name="box">
    /// Inspector or fullscreen log control.
    /// </param>
    /// <param name="value">
    /// Current page of output.
    /// </param>
    public static void SetTranscript(TextBox box, LogSnapshot value) => box.SetValue(TranscriptProperty, value);

    internal static bool AtEnd(TextBox box) =>
        box.VerticalOffset + box.ViewportHeight >= box.ExtentHeight - END_TOLERANCE;

    internal static void Update(TextBox box, string next) => Update(box, next, null, null);

    private static void Update(TextBox box, string next, LogSnapshot? previous, LogSnapshot? page)
    {
        var current = box.Text;
        var mapped = previous?.FirstEvent != null && page?.FirstEvent != null && previous.Text == current;
        var rolled = mapped && previous!.FirstEvent != page!.FirstEvent;
        if (current == next && !rolled) return;
        var vertical = box.VerticalOffset;
        var horizontal = box.HorizontalOffset;
        var start = box.SelectionStart;
        var length = box.SelectionLength;
        var follow = length == 0 && AtEnd(box);
        var append = !rolled && next.StartsWith(current, StringComparison.Ordinal);
        var anchor = -1;
        var top = 0d;
        if (!follow && !append && mapped && box.IsVisible)
        {
            var line = box.GetFirstVisibleLineIndex();
            var first = line < 0 ? -1 : box.GetCharacterIndexFromLineIndex(line);
            anchor = page!.Translate(previous!, first);
            if (anchor >= 0) top = box.GetRectFromCharacterIndex(first).Top;
            else if (rolled) vertical = 0;
        }

        if (append) box.AppendText(next[current.Length..]);
        else box.Text = next;
        if (follow)
        {
            box.ScrollToEnd();
            return;
        }
        if (!append && length > 0)
        {
            var target = mapped ? page!.Translate(previous!, start) : start;
            if (target >= 0 && target + length <= next.Length &&
                next.AsSpan(target, length).SequenceEqual(current.AsSpan(start, length)) &&
                (!mapped || page!.Translate(previous!, start + length - 1) == target + length - 1))
                box.Select(target, length);
            else box.Select(0, 0);
        }
        if (anchor >= 0)
        {
            box.UpdateLayout();
            var currentTop = box.GetRectFromCharacterIndex(anchor).Top;
            if (double.IsFinite(currentTop) && double.IsFinite(top))
                vertical = box.VerticalOffset + currentTop - top;
        }
        box.ScrollToVerticalOffset(vertical);
        box.ScrollToHorizontalOffset(horizontal);
    }

    private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var page = args.NewValue as LogSnapshot;
        Update((TextBox)target, page?.Text ?? "", args.OldValue as LogSnapshot, page);
    }

    public static readonly DependencyProperty TranscriptProperty = DependencyProperty.RegisterAttached(
        "Transcript", typeof(LogSnapshot), typeof(LiveOutput), new PropertyMetadata(null, Changed));
    private const double END_TOLERANCE = 1;
}
