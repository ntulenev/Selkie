using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Selkie.App.Views;

/// <summary>
/// Runs bounded browser acceptance steps and prepares optional AI review with screenshot evidence.
/// </summary>
public partial class StudioWindow
{
    private void SaveScenario(object sender, RoutedEventArgs e)
    {
        try
        {
            _ = BrowserChecks.Parse(Scenario.Text);
            _board.Workspace.Scenarios[_project.Id] = Scenario.Text;
            _board.SaveLayout();
            Notice.Text = "Scenario saved for this project.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void CancelCheck(object sender, RoutedEventArgs e) => _check?.Cancel();

    private async void CheckPage(object sender, RoutedEventArgs e)
    {
        if (_check != null) return;
        try
        {
            _ = BrowserChecks.Parse(Scenario.Text);
            var browser = _web?.CoreWebView2 ?? throw new InvalidOperationException("Load a local preview first.");
            if (!DeveloperWindow.Local(browser.Source)) throw new InvalidOperationException("Load a local preview.");
            if (MessageBox.Show(this, $"Run these steps against {browser.Source}?\n\n{Scenario.Text}",
                "Run acceptance checks", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                == MessageBoxResult.Yes) await RunChecks();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    internal async Task RunChecks()
    {
        var browser = _web?.CoreWebView2 ?? throw new InvalidOperationException("Load a local preview first.");
        var origin = new Uri(browser.Source).GetLeftPart(UriPartial.Authority);
        var steps = BrowserChecks.Parse(Scenario.Text);
        using var lifetime = new CancellationTokenSource();
        _check = lifetime;
        var token = lifetime.Token;
        CheckButton.IsEnabled = Checkout.IsEnabled = false;
        Results.Clear();
        _evidence = null;
        BrowserTab.IsSelected = true;
        try
        {
            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var passed = await Evaluate(browser, origin, steps,
                (ok, step) => Results.AppendText((ok ? "PASS   " : "FAIL   ") + step + "\n"), token);
            await Task.Delay(_retryDelay, token);
            _evidence = await Snapshot().WaitAsync(_stepTimeout, token);
            if (_exceptions > 0)
            {
                Results.AppendText($"FAIL   {_exceptions} unhandled browser exceptions since navigation\n");
                passed = false;
            }
            Notice.Text = passed ? "Checks passed · Screenshot ready" : "Check failed · Screenshot ready";
        }
        catch (OperationCanceledException) { Results.AppendText("Cancelled\n"); }
        catch (Exception ex) { Results.AppendText("Error · " + ex.Message); }
        finally
        {
            _check = null;
            CheckButton.IsEnabled = Checkout.IsEnabled = true;
            if (!_closed) QaTab.IsSelected = true;
        }
    }

    private static async Task<bool> Evaluate(Microsoft.Web.WebView2.Core.CoreWebView2 browser,
        string origin, string[] steps, Action<bool, string> report, CancellationToken token)
    {
        var passed = true;
        foreach (var step in steps)
        {
            var script = BrowserChecks.Script(step);
            var matched = false;
            for (var attempt = 0; attempt < RETRIES; attempt++)
            {
                token.ThrowIfCancellationRequested();
                if (!DeveloperWindow.Local(browser.Source) ||
                    new Uri(browser.Source).GetLeftPart(UriPartial.Authority) != origin)
                    throw new InvalidOperationException("Preview origin changed.");
                var result = await browser.ExecuteScriptAsync(script).WaitAsync(_stepTimeout, token);
                if (result == "true") { matched = true; break; }
                await Task.Delay(_retryDelay, token);
            }
            report(matched, step);
            if (!matched) { passed = false; break; }
        }
        return passed;
    }

    private void ReviewChecks(object sender, RoutedEventArgs e)
    {
        if (Results.Text.Length == 0) { Notice.Text = "Run a scenario first."; return; }
        if (_evidence != null)
        {
            using var stream = new MemoryStream(_evidence);
            SetImage(BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
        }
        Prepare("Review these browser results for defects and suggest regression tests.", Results.Text);
    }

    private void Propose(object sender, RoutedEventArgs e) =>
        Prepare("Draft an acceptance scenario for this project. Inspect source without modifying files.",
            "Return up to 30 lines using only text Expected text, exists CSS, click CSS or fill CSS|value.\n" +
            _task?.Title);

    internal bool EvidenceReady => _evidence != null;

    private const int RETRIES = 20;
    private static readonly TimeSpan _retryDelay = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan _stepTimeout = TimeSpan.FromSeconds(6);
    private CancellationTokenSource? _check;
    private byte[]? _evidence;
}
