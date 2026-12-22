using Selkie.Models.Board;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Selkie.App.Hosting;
using Selkie.Presentation;

namespace Selkie.App.Views;

/// <summary>
/// Coordinates manual service tests and reviewable feedback without sharing credentials.
/// </summary>
public partial class StudioWindow
{
    private void LoadRequests()
    {
        RequestMethod.ItemsSource = SavedRequest.Operations.Select(value => new { Value = value, Label = value });
        RequestMethod.SelectedIndex = 0;
        Collection.ItemsSource = _board.Workspace.Requests.GetValueOrDefault(_project.Id) ?? [];
        RequestUrl.Text = Endpoint.Text;
    }

    private SavedRequest RequestSpec() => new()
    {
        Name = RequestName.Text.Trim(), Address = RequestUrl.Text.Trim(), Method = (string)RequestMethod.SelectedValue,
        Expect = Expected.Text.Trim(), Body = RequestBody.Text, Tool = ToolName.Text.Trim()
    };

    private void PickRequest(object sender, SelectionChangedEventArgs e)
    {
        if (Collection.SelectedItem is not SavedRequest spec) return;
        RequestName.Text = spec.Name;
        RequestMethod.SelectedValue = spec.Method;
        RequestUrl.Text = spec.Address;
        ToolName.Text = spec.Tool;
        Expected.Text = spec.Expect;
        RequestBody.Text = spec.Body;
        Bearer.Clear();
    }

    private async void SaveRequest(object sender, RoutedEventArgs e)
    {
        try
        {
            var spec = RequestSpec();
            spec.Validate();
            if (spec.Name.Length == 0) throw new ArgumentException("Name this request first.");
            var list = _board.Workspace.Requests.GetValueOrDefault(_project.Id) ?? [];
            var updated = list.Where(r => r.Name != spec.Name).ToList();
            if (sender == StoreRequest) updated.Add(spec);
            _board.Workspace.Requests[_project.Id] = updated;
            await _board.SaveLayoutAsync();
            Collection.ItemsSource = updated;
            if (sender == StoreRequest) Collection.SelectedItem = spec;
            Notice.Text = "Collection updated locally.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async void SendRequest(object sender, RoutedEventArgs e)
    {
        var spec = RequestSpec();
        var sendsBody = spec.Method is not ("OpenAPI" or "MCP list") && spec.Body.Length > 0;
        var body = sendsBody ? $"\n\nRequest body or tool arguments\n{spec.Body}" : "";
        if ((sendsBody || spec.Method is not ("GET" or "OpenAPI" or "MCP list")) &&
            Dialogs.Confirm(this, $"Send {spec.Method} {spec.Tool} to {spec.Address}? This may change data.{body}",
                "Confirm local request", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            != MessageBoxResult.Yes) return;
        SendButton.IsEnabled = false;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var secret = Bearer.Password;
        Bearer.Clear();
        RequestResult.Text = "Waiting for response…";
        try
        {
            var token = _lifetime.Token;
            RequestResult.Text = await Task.Run(() => LocalInspector.SendAsync(spec, secret, token), token);
        }
        catch (Exception ex) { RequestResult.Text = ex.GetBaseException().Message; }
        finally
        {
            _lastRequest = $"{spec.Method} {spec.Address} {spec.Tool}\n{RequestResult.Text}";
            Notice.Text = $"Request finished in {timer.ElapsedMilliseconds:N0} ms";
            SendButton.IsEnabled = true;
        }
    }

    private void FixRequest(object sender, RoutedEventArgs e)
    {
        if (_lastRequest.Length == 0 || !SendButton.IsEnabled) return;
        Prepare("Diagnose this local request, fix the failure and add a regression test.",
            TextPreview.Prefix(_lastRequest, MaxFeedback));
    }

    private void Compare(object sender, RoutedEventArgs e)
    {
        if (Sheet.Background is not ImageBrush { ImageSource: BitmapSource current })
        {
            Notice.Text = "Capture or paste a screenshot first.";
            return;
        }
        if (sender == RememberImage)
        {
            _before = current;
            Notice.Text = "Baseline stored until you switch checkout or close this window.";
            return;
        }
        if (_before == null) { Notice.Text = "Set a baseline image first."; return; }
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        grid.Children.Add(new Image { Source = _before, Stretch = Stretch.Uniform });
        grid.Children.Add(new Image { Source = current, Stretch = Stretch.Uniform });
        new Window { Owner = this, Title = "Before / After · " + Difference(_before, current), Width = ActualWidth, Height = ActualHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Background, Content = grid }.ShowDialog();
    }

    private void FindError(object sender, RoutedEventArgs e)
    {
        var start = Output.SelectionStart + Output.SelectionLength;
        var line = Output.Text.Length == 0 ? -1 : Output.GetLineIndexFromCharacterIndex(Math.Min(start, Output.Text.Length - 1));
        for (var i = 1; i <= Output.LineCount; i++)
        {
            var index = (line + i) % Output.LineCount;
            var text = Output.GetLineText(index);
            if (!ErrorWords.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
            Output.Focus();
            Output.Select(Output.GetCharacterIndexFromLineIndex(index), text.TrimEnd().Length);
            Output.ScrollToLine(index);
            return;
        }
        Notice.Text = "No exception or error found in the visible log.";
    }

    private static readonly string[] ErrorWords = ["exception", "error", "fail:", "critical:"];
    private const int MaxFeedback = 8000;
    private BitmapSource? _before;
    private string _lastRequest = "";
}
