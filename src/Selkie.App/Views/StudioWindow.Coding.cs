using System.Windows;
using System.Windows.Controls;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Keeps the selected task conversation visible beside the application, source and logs.
/// </summary>
public partial class StudioWindow
{
    private void ToggleCoding(object sender, RoutedEventArgs e)
    {
        Coding.Visibility = Coding.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        if (Coding.Visibility == Visibility.Visible) { RefreshCoding(); Prompt.Focus(); }
    }

    private void RefreshCoding()
    {
        if (Coding.Visibility != Visibility.Visible || _closed) return;
        _board.RefreshIfChanged();
        var current = _board.Selected;
        var list = _board.Roadmap.ToArray();
        if (!_threads.SequenceEqual(list) || _thread != current?.Id)
        {
            _sync = true;
            _threads = list;
            Sessions.ItemsSource = list.Select(i => new Choice(i.Id.ToString(), $"{i.Stage}  ·  {i.Title}"));
            Sessions.SelectedIndex = Array.FindIndex(list, i => i.Id == current?.Id);
            _sync = false;
            if (_thread != current?.Id)
            {
                _review = null;
                Patches.ItemsSource = null;
                Patch.Clear();
                _thread = current?.Id;
            }
        }
        if (_lastCard != current || !ReferenceEquals(_lastLog, _board.History))
        {
            _lastCard = current;
            _lastLog = _board.History;
            var text = $"{current?.Title}\n{current?.Description}\n\n{_lastLog}\n{current?.Result}".Trim();
            if (Stream.Text != text)
            {
                var following = Stream.VerticalOffset >= Stream.ExtentHeight - Stream.ViewportHeight;
                var position = Stream.VerticalOffset;
                Stream.Text = text;
                if (following) Stream.ScrollToEnd();
                else Stream.ScrollToVerticalOffset(position);
            }
        }
        SessionStatus.Text = current == null ? "Start a new session" :
            $"{current.Stage} · {(current.Isolated ? current.Branch : "Project checkout")}";
        ResumeCode.IsEnabled = _board.CanContinue && !_sending;
        StopSession.IsEnabled = current?.Stage == Stage.InProgress && !_sending;
        if (Checkout.SelectedIndex == 0 && current?.Id != _task?.Id && Checkout.IsEnabled)
        {
            _task = current;
            _variant = null;
            if (Checkout.Items.Count > 1) Checkout.Items.RemoveAt(1);
            if (current?.Isolated == true) Checkout.Items.Add(new { Label = "Task · " + current.Title });
        }
    }

    private void PickSession(object sender, SelectionChangedEventArgs e)
    {
        if (!_sync && Sessions.SelectedIndex >= 0)
            _board.OpenSession(_threads[Sessions.SelectedIndex].Id);
    }

    private async void Code(object sender, RoutedEventArgs e)
    {
        if (_sending || string.IsNullOrWhiteSpace(Prompt.Text)) return;
        try
        {
            _sending = true;
            var text = Prompt.Text;
            await _board.CodeAsync(text, sender == ResumeCode);
            if (Prompt.Text == text) Prompt.Clear();
            SessionTabs.SelectedIndex = 0;
            Notice.Text = "Session saved on the board. Open the task there for any approval requests.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
        finally { _sending = false; RefreshCoding(); }
    }

    private void StopCode(object sender, RoutedEventArgs e) => _board.StopCommand.Execute(null);

    private void Quote(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SourceCode.SelectedText))
        {
            if (!Pages.IsVisible) Coding.Visibility = Visibility.Collapsed;
            ExplorerTab.IsSelected = true;
            Notice.Text = "Select code in Explorer and click Quote selection.";
            return;
        }
        Prompt.AppendText($"\n\n{FileName.Text}\n{SourceCode.SelectedText}");
    }

    private void CardFromChat(object sender, RoutedEventArgs e)
    {
        Message.Text = (Message.Text + "\n" + Prompt.Text + "\n" + _board.Selected?.Result).Trim();
        if (!Pages.IsVisible) Coding.Visibility = Visibility.Collapsed;
        FeedbackTab.IsSelected = true;
        Message.Focus();
        Notice.Text = "Review the draft and select New task.";
    }

    private void PickPatch(object sender, SelectionChangedEventArgs e) =>
        Patch.Text = _review != null && Patches.SelectedIndex >= 0 && Patches.SelectedIndex < _review.Files.Count
            ? _review.Files[Patches.SelectedIndex].Patch : "";

    private async void ReviewFile(object sender, RoutedEventArgs e)
    {
        if (_board.Selected is not { } item) return;
        try
        {
            var action = ((Button)sender).Tag is string tag ? Enum.Parse<GitAction>(tag) : GitAction.Inspect;
            GitReview? snapshot = null;
            if (action != GitAction.Inspect)
            {
                if (_thread != item.Id || _review == null || Patches.SelectedIndex < 0)
                    throw new InvalidOperationException("Inspect and select a pending file first.");
                var file = _review.Files[Patches.SelectedIndex];
                var operation = action == GitAction.RestoreSelected ? "Discard unstaged changes to" : "Commit";
                if (MessageBox.Show(this, $"{operation} {file.Path} on {item.Branch}?", "Review file",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                snapshot = _review with { SelectedPaths = [file.Path] };
            }
            var result = await _board.StudioGitAsync(item, action, snapshot, _lifetime.Token);
            if (item.Id != _board.Selected?.Id) return;
            _review = result;
            Patches.ItemsSource = result.Files.Select(f => new Choice(f.Path, $"{f.Status}  {f.Path}"));
            Patches.SelectedIndex = 0;
            Notice.Text = $"{result.Files.Count} files · {result.Directory}";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private WorkItem? _lastCard;
    private string? _lastLog;
    private WorkItem[] _threads = [];
    private WorkItemId? _thread;
    private bool _sync;
    private bool _sending;
    private GitReview? _review;
}
