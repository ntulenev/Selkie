using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Selkie.App.Views;

/// <summary>
/// Fits initial window dimensions to the owner's display in device-independent units.
/// </summary>
internal static class WindowBounds
{
    internal static void Fit(Window dialog)
    {
        var area = SystemParameters.WorkArea.Size;
        if (dialog.Owner is { IsLoaded: true } owner)
        {
            var monitor = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(owner).Handle);
            var dpi = VisualTreeHelper.GetDpi(owner);
            area = LogicalSize(monitor.WorkingArea.Width, monitor.WorkingArea.Height, dpi);
        }
        dialog.MinWidth = Math.Min(dialog.MinWidth, area.Width);
        dialog.MinHeight = Math.Min(dialog.MinHeight, area.Height);
        dialog.Width = Math.Min(dialog.Width, area.Width);
        dialog.Height = Math.Min(dialog.Height, area.Height);
    }

    internal static Size LogicalSize(double width, double height, DpiScale dpi) =>
        new(width / dpi.DpiScaleX, height / dpi.DpiScaleY);
}
