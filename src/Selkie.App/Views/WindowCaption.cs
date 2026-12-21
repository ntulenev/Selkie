using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Selkie.App.Views;

/// <summary>
/// Matches native tool window captions to the loaded Selkie palette while retaining Windows frame behavior.
/// </summary>
internal static class WindowCaption
{
    internal static bool Apply(Window window)
    {
        if (window.Owner == null || window.WindowStyle == WindowStyle.None ||
            !OperatingSystem.IsWindowsVersionAtLeast(WINDOWS_NT_MAJOR, 0, WINDOWS_11_BUILD) ||
            SystemParameters.HighContrast)
            return false;

        if (window.TryFindResource("Sidebar") is not SolidColorBrush background ||
            window.TryFindResource("Ink") is not SolidColorBrush text)
            return false;

        var handle = new WindowInteropHelper(window).Handle;
        return SetColor(handle, DWMWA_CAPTION_COLOR, background.Color) &&
            SetColor(handle, DWMWA_TEXT_COLOR, text.Color);
    }

    private static bool SetColor(IntPtr handle, int attribute, Color color)
    {
        var value = System.Drawing.ColorTranslator.ToWin32(System.Drawing.Color.FromArgb(color.R, color.G, color.B));
        // A system that declines a color override retains its normal window decorations.
        return DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int)) == 0;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private const int WINDOWS_NT_MAJOR = 10;
    private const int WINDOWS_11_BUILD = 22000;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;
}
