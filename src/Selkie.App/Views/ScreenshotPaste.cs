using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Intercepts only image paste gestures and keeps ordinary text editing intact.
/// </summary>
internal static class ScreenshotPaste
{
    internal static void Handle(KeyEventArgs e, BoardViewModel board, bool feedback) =>
        Handle(e, png => board.PasteScreenshot(png, feedback));

    internal static void Handle(KeyEventArgs e, Action<byte[]> paste)
    {
        if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control) return;
        try
        {
            if (Clipboard.ContainsText() || !Clipboard.ContainsImage() || Clipboard.GetImage() is not { } image) return;
            e.Handled = true;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            paste(stream.ToArray());
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException
            or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException
            or InvalidDataException)
        {
            DesktopDialogs.Notify(error.Message, "Paste screenshot");
        }
    }
}
