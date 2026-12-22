using Selkie.Presentation.ViewModels;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Selkie.App.Views;

/// <summary>
/// Marks up a local image and prepares a reviewable editor draft without starting an agent.
/// </summary>
public partial class StudioWindow
{
    private FeedbackDrawing Drawing => _drawing ??= new FeedbackDrawing(Sheet);

    private void SetImage(BitmapSource image) => Drawing.SetImage(image);

    private void ResetImage() => Drawing.ResetImage();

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
        Drawing.Arrow = sender == ArrowTool;
        Notice.Text = Drawing.Arrow ? "Draw an arrow" : "Draw a rectangle";
    }

    private void Undo(object sender, RoutedEventArgs e) => Drawing.Undo();

    private void BeginMark(object sender, MouseButtonEventArgs e) => Drawing.BeginMark(e.GetPosition(Sheet));

    private void Draw(object sender, MouseEventArgs e) => Drawing.Draw(e.GetPosition(Sheet));

    private void EndMark(object sender, MouseButtonEventArgs e) => Drawing.EndMark();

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
            var image = Drawing.Encode();
            if (image?.Length > Selkie.Models.Board.TaskAttachment.MAX_BYTES)
                throw new InvalidOperationException("Capture a smaller image for this task.");
            if (!follow && _board.Workspace.Drafts.ContainsKey($"new-{_project.Id.Value}") &&
                Dialogs.Confirm(this, "Append to your existing task draft?", "New task",
                    MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            if (!follow) _board.EditCommand.Execute(EditorMode.New);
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
    private FeedbackDrawing? _drawing;
}
