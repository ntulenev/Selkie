using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Selkie.Models.Board;

namespace Selkie.App.Views;

/// <summary>
/// Loads approved local thumbnails into memory so removing an attachment releases its file immediately.
/// </summary>
public sealed class AttachmentPreview : Image
{
    /// <summary>
    /// Updates the thumbnail when a draft is restored or a new image is attached.
    /// </summary>
    public AttachmentPreview()
    {
        DataContextChanged += (_, args) =>
        {
            Source = null;
            Visibility = Visibility.Collapsed;
            if (args.NewValue is not TaskAttachment { ImageType: "png" or "jpeg" } file) return;
            try
            {
                if (new FileInfo(file.Path).Length > TaskAttachment.MAX_BYTES) return;
                var bytes = File.ReadAllBytes(file.Path);
                file.Verify(bytes);
                using var stream = new MemoryStream(bytes);
                var preview = new BitmapImage();
                preview.BeginInit();
                preview.CacheOption = BitmapCacheOption.OnLoad;
                preview.DecodePixelWidth = THUMBNAIL_WIDTH;
                preview.StreamSource = stream;
                preview.EndInit();
                preview.Freeze();
                Source = preview;
                Visibility = Visibility.Visible;
            }
            catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException
                or InvalidDataException or ArgumentException or FormatException or InvalidOperationException)
            {
                // Missing or changed inputs remain removable and will be validated again at execution.
            }
        };
    }

    private const int THUMBNAIL_WIDTH = 240;
}
