using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Selkie.App.Views;

/// <summary>
/// Hosts a loopback browser with viewport presets and local screenshot capture.
/// </summary>
public partial class StudioWindow
{
    private async Task Navigate()
    {
        try
        {
            var address = Address.Text;
            if (!DeveloperWindow.Local(address)) throw new ArgumentException("Enter a loopback HTTP or HTTPS URL.");
            BrowserTab.IsSelected = true;
            if (_web == null)
            {
                _web = new WebView2();
                Surface.Children.Add(_web);
                ResizeBrowser(this, null);
            }
            var web = _web;
            if (web.CoreWebView2 == null)
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Selkie", "Preview");
                var environment = await CoreWebView2Environment.CreateAsync(null, folder);
                if (_closed || _web != web) return;
                await web.EnsureCoreWebView2Async(environment);
                if (_closed || _web != web) return;
                var browser = web.CoreWebView2 ?? throw new InvalidOperationException("WebView2 unavailable.");
                browser.Settings.AreHostObjectsAllowed = false;
                browser.Settings.IsWebMessageEnabled = false;
                browser.NavigationStarting += (_, args) => args.Cancel = !DeveloperWindow.Local(args.Uri);
                browser.NewWindowRequested += (_, args) => args.Handled = true;
                browser.DownloadStarting += (_, args) => args.Cancel = true;
                browser.PermissionRequested += (_, args) => args.State = CoreWebView2PermissionState.Deny;
                browser.SourceChanged += (_, _) => Address.Text = browser.Source;
            }
            web.CoreWebView2.Navigate(address);
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async void Go(object sender, RoutedEventArgs e) => await Navigate();

    private void NavigateKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Go(sender, e);
    }

    private void External(object sender, RoutedEventArgs e)
    {
        if (!DeveloperWindow.Local(Address.Text)) { Notice.Text = "Use a local URL."; return; }
        try { Process.Start(new ProcessStartInfo(new Uri(Address.Text).AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void Back(object sender, RoutedEventArgs e) => _web?.CoreWebView2?.GoBack();
    private void Forward(object sender, RoutedEventArgs e) => _web?.CoreWebView2?.GoForward();
    private void ReloadPage(object sender, RoutedEventArgs e) => _web?.CoreWebView2?.Reload();

    private void ResizeBrowser(object sender, SelectionChangedEventArgs? e)
    {
        if (_web != null)
            _web.Width = Viewport.SelectedIndex switch { 0 => double.NaN, 1 => TABLET, _ => PHONE };
    }

    private void Full(object sender, RoutedEventArgs e)
    {
        var expand = Header.IsVisible;
        Header.Visibility = Footer.Visibility = expand ? Visibility.Collapsed : Visibility.Visible;
        if (expand) _prior = WindowState;
        WindowState = expand ? WindowState.Maximized : _prior;
    }

    private async Task<byte[]> Snapshot()
    {
        var browser = _web?.CoreWebView2 ?? throw new InvalidOperationException("Load a preview first.");
        using var buffer = new MemoryStream();
        await browser.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, buffer);
        return buffer.ToArray();
    }

    private async void Capture(object sender, RoutedEventArgs e)
    {
        try
        {
            using var image = new MemoryStream(await Snapshot());
            if (!Header.IsVisible) Full(sender, e);
            SetImage(BitmapFrame.Create(image, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            FeedbackTab.IsSelected = true;
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private const int PHONE = 390;
    private const int TABLET = 768;
    private WindowState _prior;
    private WebView2? _web;
}
