using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Selkie.App.Hosting;

namespace Selkie.App.Views;

/// <summary>
/// Reviews saved assertions, probes visible desktop controls and measures screenshot differences.
/// </summary>
public partial class StudioWindow
{
    private void ShowSuite() => SuiteState.Text = _services.Suites.TryGetValue(_root, out var saved)
        ? $"{saved.Checks.Length + (saved.Browser == null ? 0 : 1)} armed · checkout only" : "Off";

    private async void TestSuite(object sender, RoutedEventArgs e)
    {
        try
        {
            var root = _root;
            if (sender == DisableSuite)
            {
                _services.Suites.TryRemove(root, out _);
                ShowSuite();
                return;
            }
            var suite = (_board.Workspace.Requests.GetValueOrDefault(_project.Id) ?? [])
                .Where(r => !string.IsNullOrWhiteSpace(r.Expect)).ToArray();
            var browser = TestBrowser.IsChecked == true ? CaptureBrowserTrial() : null;
            var watch = WatchRuntime.IsChecked == true;
            if (watch && TestServices.IsChecked != true)
                throw new ArgumentException("Select Start services for tests to monitor service output.");
            if (suite.Length == 0 && browser == null && !watch)
                throw new ArgumentException("Save a request assertion or select a browser scenario.");
            var profiles = TestServices.IsChecked == true ? ServiceGroup.Order(_saved).ToArray() : [];
            foreach (var profile in profiles) _services.Validate(root, profile);
            var snapshot = new AcceptanceSuite { Checks = suite, Profiles = profiles, Browser = browser, MonitorRuntime = watch };
            var commands = string.Join("\n", profiles.Select(p =>
                $"{p.Folder} · {p.Command} · stop {p.StopCommand} · secret variable {p.SecretName}"));
            var summary = commands + "\n" + string.Join("\n", suite.Select(s => $"{s.Method} {s.Address} {s.Tool} · {s.Expect} · {s.Body}"));
            if (watch) summary += "\nFail on service exit or recognized runtime errors. Record source locations.";
            if (browser != null)
                summary += $"\nBrowser · {Endpoint.Text}\n{Scenario.Text}\nSave screenshots under %LOCALAPPDATA%\\Selkie\\Evidence.";
            if (Dialogs.Confirm(this, $"{root}\n{summary}\n\nRequests can modify data. Use disposable services. " +
                "Armed requests repeat after successful project tests in this checkout until disarmed or exit.",
                sender == EnableSuite ? "Arm these requests?" : "Test once?", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (sender == EnableSuite)
            {
                _services.Suites[root] = snapshot;
                ShowSuite();
                return;
            }
            var token = _lifetime.Token;
            RequestResult.Clear();
            Pages.IsEnabled = Checkout.IsEnabled = false;
            try
            {
                await AcceptanceVerifier.Replay(root, snapshot, _services,
                    (_, line) => RequestResult.AppendText(line + "\n"), () => !_closed, token);
            }
            finally { Pages.IsEnabled = Checkout.IsEnabled = true; }
        }
        catch (Exception ex) { RequestResult.AppendText($"FAIL · {ex.GetBaseException().Message}\n"); }
    }

    private async void ProbeControl(object sender, RoutedEventArgs e)
    {
        try
        {
            var key = AutomationKey.Text.Trim();
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            using var process = Process.GetProcessById(int.Parse(ProcessNumber.Text));
            var handle = process.MainWindowHandle;
            if (handle == IntPtr.Zero) throw new ArgumentException("No visible main window.");
            var visible = await Task.Run(() =>
            {
                var window = AutomationElement.FromHandle(handle);
                var match = window.FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, key));
                return match != null && !match.Current.IsOffscreen;
            }).WaitAsync(TimeSpan.FromSeconds(5));
            Results.Text = $"{(visible ? "PASS" : "FAIL")} · {key}";
        }
        catch (Exception ex) { Results.Text = ex.GetBaseException().Message; }
    }

    internal static string Difference(BitmapSource first, BitmapSource second)
    {
        const int maxPixels = 8_500_000;
        if (first.PixelWidth != second.PixelWidth || first.PixelHeight != second.PixelHeight)
            return "Size changed";
        var size = (long)first.PixelWidth * first.PixelHeight;
        if (size > maxPixels) return "Large images · inspect visually";
        var old = Pixels(first);
        var next = Pixels(second);
        var changed = 0;
        for (var index = 0; index < old.Length; index++)
            if (old[index] != next[index]) changed++;
        return $"{changed:N0} {(changed == 1 ? "pixel" : "pixels")} changed ({(double)changed / size:P2})";

        static int[] Pixels(BitmapSource image)
        {
            var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var buffer = new int[converted.PixelWidth * converted.PixelHeight];
            converted.CopyPixels(buffer, converted.PixelWidth * sizeof(int), 0);
            return buffer;
        }
    }

    private int _exceptions;
}
