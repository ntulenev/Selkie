using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Selkie.Models.Board;

namespace Selkie.App.Views;

/// <summary>
/// Loads approved local thumbnails into memory so removing an attachment releases its file immediately.
/// </summary>
public sealed class AttachmentPreview : Grid
{
    /// <summary>
    /// Updates the thumbnail when a draft is restored or a new image is attached.
    /// </summary>
    public AttachmentPreview()
    {
        DataContextChanged += (_, _) => Refresh();
        Loaded += (_, _) => Refresh();
        Unloaded += (_, _) => _request?.Cancel();
        Children.Add(_image);
        Children.Add(_message);
    }

    internal BitmapSource? Source => _image.Source as BitmapSource;
    internal string Status => _message.Text;

    private async void Refresh()
    {
        _request?.Cancel();
        _image.Source = null;
        _message.Text = string.Empty;
        Visibility = Visibility.Collapsed;
        if (!IsLoaded || DataContext is not TaskAttachment { ImageType: "png" or "jpeg" } file) return;
        Visibility = Visibility.Visible;
        _message.Text = "Loading…";
        using var request = new CancellationTokenSource();
        _request = request;
        try
        {
            var preview = await Task.Run(() => Decode(file, request.Token), request.Token);
            if (request.IsCancellationRequested || !ReferenceEquals(DataContext, file)) return;
            _image.Source = preview;
            _message.Text = string.Empty;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException
            or InvalidDataException or ArgumentException or FormatException or InvalidOperationException
            or System.Runtime.InteropServices.COMException)
        {
            if (request.IsCancellationRequested || !ReferenceEquals(DataContext, file)) return;
            _message.Text = error switch
            {
                FileNotFoundException or DirectoryNotFoundException => "File missing",
                InvalidDataException => "File changed",
                _ => "No preview"
            };
        }
        finally
        {
            if (_request == request) _request = null;
        }
    }

    private static BitmapImage Decode(TaskAttachment file, CancellationToken token)
    {
        byte[] bytes;
        using (var input = File.OpenRead(file.Path))
        {
            if (input.Length > TaskAttachment.MAX_BYTES) throw new InvalidDataException();
            bytes = new byte[input.Length];
            input.ReadExactly(bytes);
        }
        token.ThrowIfCancellationRequested();
        file.Verify(bytes);
        using var stream = new MemoryStream(bytes);
        var preview = new BitmapImage();
        preview.BeginInit();
        preview.CacheOption = BitmapCacheOption.OnLoad;
        preview.DecodePixelWidth = THUMBNAIL_WIDTH;
        preview.StreamSource = stream;
        preview.EndInit();
        preview.Freeze();
        return preview;
    }

    private readonly Image _image = new();
    private readonly TextBlock _message = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = TextAlignment.Center
    };
    private CancellationTokenSource? _request;
    private const int THUMBNAIL_WIDTH = 240;
}
