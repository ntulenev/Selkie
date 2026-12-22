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
    private async void SaveScenario(object sender, RoutedEventArgs e)
    {
        try
        {
            _ = BrowserChecks.Parse(Scenario.Text);
            _board.Workspace.Scenarios[_project.Id] = Scenario.Text;
            await _board.SaveLayoutAsync();
            Notice.Text = "Scenario saved for this project.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void CancelCheck(object sender, RoutedEventArgs e)
    {
        if (_check == null) return;
        CancelChecks.IsEnabled = false;
        Notice.Text = "Cancelling checks…";
        _check.Cancel();
    }

    private async Task WithCheckProgress(Func<CancellationToken, Task> action)
    {
        if (_closed || _combined || _check != null || _package != null || !Pages.IsEnabled) return;
        using var session = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _check = session;
        _combined = true;
        Pages.IsEnabled = Checkout.IsEnabled = false;
        var previousFooter = Footer.Visibility;
        Footer.Visibility = Visibility.Visible;
        CancelChecks.Visibility = Visibility.Visible;
        CancelChecks.IsEnabled = CheckProgress.Busy = true;
        try { await action(session.Token); }
        catch (OperationCanceledException) when (session.IsCancellationRequested)
        {
            Results.AppendText("Cancelled\n");
            Notice.Text = "Checks cancelled. Running services stay active.";
        }
        catch (Exception ex)
        {
            Notice.Text = ex.GetBaseException().Message;
            Results.AppendText($"Error · {Notice.Text}\n");
        }
        finally
        {
            CheckProgress.Busy = false;
            CancelChecks.Visibility = Visibility.Collapsed;
            Footer.Visibility = previousFooter;
            _check = null;
            _combined = false;
            Pages.IsEnabled = Checkout.IsEnabled = true;
        }
    }

    private async void CheckPage(object sender, RoutedEventArgs e)
    {
        if (_check != null) return;
        try
        {
            _ = BrowserChecks.Parse(Scenario.Text);
            var browser = _web?.CoreWebView2 ?? throw new InvalidOperationException("Load a local preview first.");
            if (!DeveloperWindow.Local(browser.Source)) throw new InvalidOperationException("Load a local preview.");
            if (Dialogs.Confirm(this, $"Run these steps against {browser.Source}?\n\n{Scenario.Text}",
                "Run acceptance checks", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                == MessageBoxResult.Yes) await RunChecks();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    internal Task RunChecks(string? replay = null) =>
        WithCheckProgress(token => EvaluatePage(replay, token));

    private async Task EvaluatePage(string? replay, CancellationToken token)
    {
        var browser = _web?.CoreWebView2 ?? throw new InvalidOperationException("Load a local preview first.");
        var origin = new Uri(browser.Source).GetLeftPart(UriPartial.Authority);
        var location = browser.Source;
        var scenario = replay ?? Scenario.Text;
        var steps = BrowserChecks.Parse(scenario);
        Notice.Text = $"Running browser checks · 0 of {steps.Length}";
        Results.Clear();
        _evidence = null;
        BrowserTab.IsSelected = true;
        try
        {
            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            token.ThrowIfCancellationRequested();
            var completed = 0;
            var passed = await Evaluate(browser, origin, steps, (ok, step) =>
            {
                Results.AppendText((ok ? "PASS   " : "FAIL   ") + step + "\n");
                Notice.Text = $"Running browser checks · {++completed} of {steps.Length}";
            }, token);
            Notice.Text = "Capturing check results…";
            await Task.Delay(BrowserChecksViewModel.RetryDelay, token);
            _evidence = await Snapshot().WaitAsync(BrowserChecksViewModel.StepTimeout, token);
            if (_exceptions > 0)
            {
                Results.AppendText($"FAIL   {_exceptions} unhandled browser exceptions since navigation\n");
                passed = false;
            }
            if (!passed)
            {
                _checks.FailedUrl = location;
                _checks.FailedScenario = scenario;
                ReplayButton.IsEnabled = true;
                var runs = _services.Services.Where(r => r.Root == _root);
                foreach (var run in runs)
                {
                    var hint = Hosting.RuntimeEvidence.Describe(run.Output);
                    if (hint.Length > 0) Results.AppendText($"Service · {run.Profile.Name} · {hint}\n");
                }
            }
            Notice.Text = replay == null ? (passed ? "Checks passed · Screenshot ready" : "Check failed · Replay available")
                : passed ? "Replay passed · Failure no longer reproduced" : "Replay failed · Compare the new evidence";
        }
        finally
        {
            if (!_closed)
            {
                if (QaTab.Visibility != Visibility.Visible)
                {
                    FocusMode.IsChecked = false;
                    ApplyMode();
                }
                QaTab.IsSelected = true;
            }
        }
    }

    private async void ConfirmReplay(object sender, RoutedEventArgs e)
    {
        if (_checks.FailedScenario == null || _checks.FailedUrl == null || _check != null) return;
        if (Dialogs.Confirm(this, $"Reload {_checks.FailedUrl} and repeat these actions? They may modify local data.\n\n" +
            _checks.FailedScenario, "Replay last failure", MessageBoxButton.YesNo, MessageBoxImage.Warning,
            MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try { await ReplayFailure(); }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    internal Task ReplayFailure()
    {
        if (_checks.FailedUrl == null || _checks.FailedScenario == null) return Task.CompletedTask;
        var scenario = _checks.FailedScenario;
        return WithCheckProgress(async token =>
        {
            Notice.Text = "Reloading failed scenario…";
            Address.Text = _checks.FailedUrl;
            await Navigate(true, token);
            token.ThrowIfCancellationRequested();
            await EvaluatePage(scenario, token);
        });
    }

    private static Task<bool> Evaluate(Microsoft.Web.WebView2.Core.CoreWebView2 browser,
        string origin, string[] steps, Action<bool, string> report, CancellationToken token) =>
        BrowserChecksViewModel.Evaluate(steps, () => DeveloperWindow.Local(browser.Source) &&
            new Uri(browser.Source).GetLeftPart(UriPartial.Authority) == origin,
            browser.ExecuteScriptAsync, report, token);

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

    private readonly BrowserChecksViewModel _checks = new();
    private CancellationTokenSource? _check;
    private byte[]? _evidence;
}
