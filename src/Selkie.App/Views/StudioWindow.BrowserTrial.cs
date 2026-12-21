using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Selkie.App.Hosting;

namespace Selkie.App.Views;

/// <summary>
/// Replays an approved local scenario on the desktop dispatcher and records a final image.
/// </summary>
public partial class StudioWindow
{
    internal static async Task<(bool Passed, string Evidence)> BrowserTrial(string address, string scenario,
        string directory, CancellationToken token)
    {
        if (!LoopbackEndpoint.Accepts(address)) throw new ArgumentException("Enter the local Preview URL under Run.");
        var steps = BrowserChecks.Parse(scenario);
        var origin = new Uri(address).GetLeftPart(UriPartial.Authority);
        using var web = new WebView2();
        const int width = 1100;
        const int height = 750;
        const int offscreen = -30000;
        var host = new Window
        {
            ShowInTaskbar = false, ShowActivated = false, Title = "Selkie · acceptance check",
            WindowStartupLocation = WindowStartupLocation.Manual, Top = offscreen, Left = offscreen,
            Width = width, Height = height, Content = web
        };
        try
        {
            token.ThrowIfCancellationRequested();
            host.Show();
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Selkie", "AcceptanceBrowser");
            var environment = await CoreWebView2Environment.CreateAsync(null, folder).WaitAsync(_pageTimeout, token);
            await web.EnsureCoreWebView2Async(environment).WaitAsync(_pageTimeout, token);
            var browser = web.CoreWebView2 ?? throw new InvalidOperationException("WebView2 unavailable.");
            browser.Settings.AreHostObjectsAllowed = false;
            browser.Settings.IsWebMessageEnabled = false;
            browser.Settings.AreDefaultScriptDialogsEnabled = false;
            browser.NewWindowRequested += (_, args) => args.Handled = true;
            browser.DownloadStarting += (_, args) => args.Cancel = true;
            browser.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
            browser.ScriptDialogOpening += (_, args) => { };
            var errors = 0;
            var receiver = browser.GetDevToolsProtocolEventReceiver("Runtime.exceptionThrown");
            receiver.DevToolsProtocolEventReceived += (_, _) => errors++;
            await browser.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}").WaitAsync(BrowserChecksViewModel.StepTimeout, token);
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            browser.NavigationStarting += (_, args) => args.Cancel = !DeveloperWindow.Local(args.Uri) ||
                new Uri(args.Uri).GetLeftPart(UriPartial.Authority) != origin;
            browser.NavigationCompleted += (_, args) => ready.TrySetResult(args.IsSuccess && args.HttpStatusCode < HTTP_ERROR);
            token.ThrowIfCancellationRequested();
            browser.Navigate(address);
            if (!await ready.Task.WaitAsync(_pageTimeout, token))
                throw new InvalidOperationException("Could not load the approved local origin.");
            var stepNumber = 0;
            var passed = await Evaluate(browser, origin, steps, (_, _) => stepNumber++, token);
            await Task.Delay(BrowserChecksViewModel.RetryDelay, token);
            var path = Path.Combine(directory, $"check-{Guid.NewGuid():N}.png");
            Directory.CreateDirectory(directory);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            await browser.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file)
                .WaitAsync(BrowserChecksViewModel.StepTimeout, token);
            return (passed && errors == 0, $"Step {stepNumber}/{steps.Length} · {errors} browser errors · {path}");
        }
        finally { host.Close(); }
    }

    private Func<CancellationToken, Task<(bool Passed, string Evidence)>> CaptureBrowserTrial()
    {
        var address = Endpoint.Text.Trim();
        if (!LoopbackEndpoint.Accepts(address)) throw new ArgumentException("Set a local preview URL under Run.");
        var scenario = Scenario.Text;
        _ = BrowserChecks.Parse(scenario);
        var dispatcher = Dispatcher;
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Selkie", "Evidence");
        return token => dispatcher.InvokeAsync(() => BrowserTrial(address, scenario, directory, token))
            .Task.Unwrap().WaitAsync(token);
    }
}
