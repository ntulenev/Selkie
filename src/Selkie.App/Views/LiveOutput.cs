using System.Windows.Controls;

namespace Selkie.App.Views;

/// <summary>
/// Keeps a reader at the live tail only while they are already following it.
/// </summary>
internal static class LiveOutput
{
    internal static void Update(TextBox box, string next)
    {
        var current = box.Text;
        if (current == next) return;
        var vertical = box.VerticalOffset;
        var horizontal = box.HorizontalOffset;
        var start = box.SelectionStart;
        var length = box.SelectionLength;
        var follow = length == 0 && vertical + box.ViewportHeight >= box.ExtentHeight - END_TOLERANCE;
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

    private const double END_TOLERANCE = 1;
}
