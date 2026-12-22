using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Selkie.App.Views;

/// <summary>
/// Maintains annotations and renders the current Studio feedback image.
/// </summary>
internal sealed class FeedbackDrawing
{
    internal FeedbackDrawing(Canvas sheet) => _sheet = sheet;

    internal bool Arrow { get; set; }

    internal void SetImage(BitmapSource image)
    {
        ResetImage();
        _sheet.Width = image.PixelWidth;
        _sheet.Height = image.PixelHeight;
        _sheet.Background = new ImageBrush(image);
    }

    internal void ResetImage()
    {
        EndMark();
        _sheet.Children.Clear();
        _sheet.Background = null;
        _sheet.Width = _sheet.Height = 0;
    }

    internal void Undo()
    {
        if (_sheet.Children.Count > 0) _sheet.Children.RemoveAt(_sheet.Children.Count - 1);
    }

    internal void BeginMark(Point origin)
    {
        _origin = origin;
        _mark = new Polyline { Stroke = Brushes.OrangeRed, StrokeThickness = STROKE };
        _sheet.Children.Add(_mark);
        _sheet.CaptureMouse();
    }

    internal void Draw(Point end)
    {
        if (_mark == null) return;
        var delta = end - _origin;
        if (delta.Length < 1) return;
        delta.Normalize();
        var normal = new Vector(-delta.Y, delta.X) * WING;
        var neck = end - delta * HEAD;
        _mark.Points = Arrow
            ? [_origin, end, neck + normal, end, neck - normal]
            : [_origin, new Point(end.X, _origin.Y), end, new Point(_origin.X, end.Y), _origin];
    }

    internal void EndMark()
    {
        _mark = null;
        if (_sheet.IsMouseCaptured) _sheet.ReleaseMouseCapture();
    }

    internal byte[]? Encode()
    {
        if (_sheet.Background == null) return null;
        var bitmap = new RenderTargetBitmap((int)_sheet.Width, (int)_sheet.Height, DPI, DPI, PixelFormats.Pbgra32);
        bitmap.Render(_sheet);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private const int STROKE = 4;
    private const int WING = 10;
    private const int HEAD = 22;
    private const double DPI = 96;
    private readonly Canvas _sheet;
    private Point _origin;
    private Polyline? _mark;
}
