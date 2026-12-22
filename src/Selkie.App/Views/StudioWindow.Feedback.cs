using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Selkie.App.Views;

/// <summary>
/// Marks up a local image and prepares a reviewable editor draft without starting an agent.
/// </summary>
public partial class StudioWindow
{
    private void SetImage(BitmapSource image)
    {
        ResetImage();
        Sheet.Width = image.PixelWidth;
        Sheet.Height = image.PixelHeight;
        Sheet.Background = new ImageBrush(image);
    }

    private void ResetImage()
    {
        Sheet.Children.Clear();
        Sheet.Background = null;
        Sheet.Width = Sheet.Height = 0;
    }

    private void Paste(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Clipboard.GetImage() is { } image) SetImage(image);
            else Notice.Text = "Copy a screenshot first.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void ClearImage(object sender, RoutedEventArgs e) => ResetImage();

    private void Shape(object sender, RoutedEventArgs e)
    {
        _arrow = ((Button)sender).Content.ToString() == "Arrow";
        Notice.Text = _arrow ? "Draw an arrow" : "Draw a rectangle";
    }

    private void Undo(object sender, RoutedEventArgs e)
    {
        if (Sheet.Children.Count > 0) Sheet.Children.RemoveAt(Sheet.Children.Count - 1);
    }

    private void BeginMark(object sender, MouseButtonEventArgs e)
    {
        _origin = e.GetPosition(Sheet);
        _mark = new Polyline { Stroke = Brushes.OrangeRed, StrokeThickness = STROKE };
        Sheet.Children.Add(_mark);
        Sheet.CaptureMouse();
    }

    private void Draw(object sender, MouseEventArgs e)
    {
        if (_mark == null) return;
        var end = e.GetPosition(Sheet);
        var delta = end - _origin;
        if (delta.Length < 1) return;
        delta.Normalize();
        var normal = new Vector(-delta.Y, delta.X) * WING;
        var neck = end - delta * HEAD;
        _mark.Points = _arrow
            ? [_origin, end, neck + normal, end, neck - normal]
            : [_origin, new Point(end.X, _origin.Y), end, new Point(_origin.X, end.Y), _origin];
    }

    private void EndMark(object sender, MouseButtonEventArgs e)
    {
        _mark = null;
        Sheet.ReleaseMouseCapture();
    }

    private byte[]? Encode()
    {
        if (Sheet.Background == null) return null;
        var bitmap = new RenderTargetBitmap((int)Sheet.Width, (int)Sheet.Height, DPI, DPI, PixelFormats.Pbgra32);
        bitmap.Render(Sheet);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private string Report()
    {
        var run = _services.Find(_root, Current().Name);
        if (run == null) throw new InvalidOperationException("Start a configuration first.");
        var log = run.Output;
        var branch = Checkout.SelectedIndex == 1 ? _task!.Branch : "project checkout";
        return $"{run.Profile.Name} · {branch}\n{_root}\n{run.Profile.Command}\n{run.Status}\n" +
            log[Math.Max(0, log.Length - REPORT_LENGTH)..];
    }

    private void CopyReport(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Report()); Notice.Text = "Diagnostics copied. Review for secrets before sharing."; }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void Diagnose(object sender, RoutedEventArgs e) =>
        PrepareDiagnostics("Explain this failure without modifying files.");

    private void DraftFix(object sender, RoutedEventArgs e) =>
        PrepareDiagnostics("Fix this failure and add a regression test.");

    private void PrepareDiagnostics(string request)
    {
        try { Prepare(request, Report()); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void Prepare(string request, string details)
    {
        FeedbackTab.IsSelected = true;
        Message.AppendText((Message.Text.Length > 0 ? "\n\n" : "") + request + "\n\n" + details);
        Notice.Text = "Review and redact sensitive data. Nothing has been sent.";
    }

    private void Draft(object sender, RoutedEventArgs e)
    {
        if (FeedbackTab.IsSelected == false) { FeedbackTab.IsSelected = true; Message.Focus(); return; }
        if (string.IsNullOrWhiteSpace(Message.Text)) { Notice.Text = "Describe what to change first."; return; }
        var follow = sender == ContinueTask;
        try
        {
            if (_board.Project?.Id != _project.Id || _board.Editing || !_board.Available ||
                follow && (!_board.CanContinue || _task?.Id != _board.Selected?.Id))
                throw new InvalidOperationException("Reopen the workspace for the selected task.");
            var image = Encode();
            if (image?.Length > Selkie.Models.Board.TaskAttachment.MAX_BYTES)
                throw new InvalidOperationException("Capture a smaller image for this task.");
            if (!follow && _board.Workspace.Drafts.ContainsKey($"new-{_project.Id.Value}") &&
                Dialogs.Confirm(this, "Append to your existing task draft?", "New task",
                    MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            if (!follow) _board.EditCommand.Execute("New");
            if (image != null) _board.PasteScreenshot(image, follow);
            if (follow) _board.Feedback = (_board.Feedback + "\n\n" + Message.Text).Trim();
            else
            {
                var editor = _board.Editor;
                if (editor.Title.Length == 0) editor.Title = Message.Text.Split('\n')[0].Trim();
                editor.Description = (editor.Description + "\n\n" + Message.Text).Trim();
            }
            FollowUp = follow;
            Close();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private const int REPORT_LENGTH = 6000;
    private const int STROKE = 4;
    private const int WING = 10;
    private const int HEAD = 22;
    private const double DPI = 96;
    private bool _arrow;
    private Point _origin;
    private Polyline? _mark;
}
