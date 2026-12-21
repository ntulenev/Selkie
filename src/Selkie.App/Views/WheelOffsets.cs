using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

namespace Selkie.App.Views;

/// <summary>
/// Accumulates direct wheel steps while WPF still reports the previous layout's offsets.
/// </summary>
internal sealed class WheelOffsets
{
    private WheelOffsets(ScrollViewer view)
    {
        view.ScrollChanged += Applied;
        view.Unloaded += Reset;
    }

    internal static bool Move(ScrollViewer view, bool horizontal, double position, double change, double limit)
    {
        var pending = _targets.GetValue(view, static viewer => new WheelOffsets(viewer));
        var origin = (horizontal ? pending._horizontal : pending._vertical) ?? position;
        var target = Math.Clamp(origin + change, 0, limit);
        if (target == origin) return false;

        // A reversal can return to the rendered offset. Queue it to cancel the previous step.
        if (horizontal)
        {
            pending._horizontal = target;
            view.ScrollToHorizontalOffset(target);
        }
        else
        {
            pending._vertical = target;
            view.ScrollToVerticalOffset(target);
        }
        return true;
    }

    private void Applied(object sender, ScrollChangedEventArgs args)
    {
        if (sender != args.OriginalSource) return;
        if (args.HorizontalChange != 0 || args.ExtentWidthChange != 0 || args.ViewportWidthChange != 0)
            _horizontal = null;
        if (args.VerticalChange != 0 || args.ExtentHeightChange != 0 || args.ViewportHeightChange != 0)
            _vertical = null;
    }

    private void Reset(object sender, RoutedEventArgs args)
    {
        _horizontal = null;
        _vertical = null;
    }

    private static readonly ConditionalWeakTable<ScrollViewer, WheelOffsets> _targets = new();
    private double? _horizontal;
    private double? _vertical;
}
