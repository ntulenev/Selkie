using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace Selkie.App.Views;

/// <summary>
/// Routes wheel input to the nearest pane that can still move in the requested direction.
/// </summary>
internal sealed class SmoothScroll
{
    private SmoothScroll(ScrollViewer view, bool horizontal)
    {
        _view = view;
        _horizontal = horizontal;
        _timer.Tick += Step;
        _view.Unloaded += Cancel;
    }

    internal static bool IsMoving => _active != null;

    internal static void Register()
    {
        EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(Wheel));
        EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseDownEvent,
            new MouseButtonEventHandler((_, _) => _active?.Stop()));
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent,
            new KeyEventHandler((_, _) => _active?.Stop()));
    }

    private static void Wheel(object sender, MouseWheelEventArgs e)
    {
        var animated = SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        if (Route(e.OriginalSource as DependencyObject, e.Delta, Keyboard.Modifiers, animated,
            SystemParameters.WheelScrollLines)) e.Handled = true;
    }

    internal static bool Route(DependencyObject? node, int delta, ModifierKeys modifiers, bool animated, int lines)
    {
        if (delta == 0 || modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return false;
        var horizontal = modifiers == ModifierKeys.Shift;
        ScrollViewer? last = null;
        while (node != null)
        {
            if (node is ComboBox { IsDropDownOpen: true }) return false;
            var view = node as ScrollViewer;
            if (node is TextBox box) view = box.Template?.FindName("PART_ContentHost", box) as ScrollViewer;
            if (view != null && view != last)
            {
                if (Move(view, delta, horizontal, animated, lines)) return true;
                last = view;
            }
            node = node is Visual or Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return false;
    }

    internal static bool Move(ScrollViewer view, int delta, bool horizontal, bool animated, int lines)
    {
        var limit = horizontal ? view.ScrollableWidth : view.ScrollableHeight;
        var visibility = horizontal ? view.HorizontalScrollBarVisibility : view.VerticalScrollBarVisibility;
        if (visibility == ScrollBarVisibility.Disabled || limit <= 0 || delta == 0) return false;
        if (lines == 0) return true;
        var position = horizontal ? view.HorizontalOffset : view.VerticalOffset;
        var page = horizontal ? view.ViewportWidth : view.ViewportHeight;
        var distance = lines < 0 ? page : Math.Min(page, lines * LINE_HEIGHT);
        if (!animated)
        {
            _active?.Stop();
            return WheelOffsets.Move(view, horizontal, position, -delta * distance / WHEEL_STEP, limit);
        }
        var origin = position;
        if (_active is { } motion && motion._view == view && motion._horizontal == horizontal)
        {
            // Keep fractional detents and rapid input, but reverse immediately on a direction change.
            if (Math.Sign(motion._target - position) == -Math.Sign(delta)) origin = motion._target;
            else motion.Stop();
        }
        var target = Math.Clamp(origin - delta * distance / WHEEL_STEP, 0, limit);
        if (target == position) return false;
        if (_active == null || _active._view != view || _active._horizontal != horizontal)
        {
            _active?.Stop();
            _active = new SmoothScroll(view, horizontal);
        }
        _active._from = position;
        _active._target = target;
        _active._elapsed.Restart();
        _active._timer.Start();
        return true;
    }

    private void Step(object? sender, EventArgs e)
    {
        var left = Math.Max(0, 1 - _elapsed.Elapsed.TotalMilliseconds / DURATION_MS);
        Offset(_view, _horizontal, _target + (_from - _target) * left * left * left);
        if (left == 0) Stop();
    }

    private static void Offset(ScrollViewer view, bool horizontal, double value)
    {
        if (horizontal) view.ScrollToHorizontalOffset(value);
        else view.ScrollToVerticalOffset(value);
    }

    private void Cancel(object sender, RoutedEventArgs e) => Stop();

    private void Stop()
    {
        _timer.Stop();
        _timer.Tick -= Step;
        _view.Unloaded -= Cancel;
        _active = null;
    }

    private const double WHEEL_STEP = 120;
    private const double LINE_HEIGHT = 16;
    private const double DURATION_MS = 125;
    private const int FRAME_MS = 16;
    [ThreadStatic] private static SmoothScroll? _active;
    private readonly ScrollViewer _view;
    private readonly bool _horizontal;
    private readonly Stopwatch _elapsed = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render)
    {
        Interval = TimeSpan.FromMilliseconds(FRAME_MS)
    };
    private double _from;
    private double _target;
}
