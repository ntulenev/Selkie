using System.Drawing;
using System.Windows;
using Selkie.App.Views;
using Selkie.Presentation;
using Forms = System.Windows.Forms;

namespace Selkie.App.Hosting;

/// <summary>
/// Owns the Windows notification icon and restores the board without interrupting agent sessions.
/// </summary>
internal sealed class DesktopTray : IDisposable, INotificationProvider
{
    internal DesktopTray(Window window, IBoardScreen screen, IWorkspaceLibrary library, IDesktopUpdates updates,
        bool visible = true)
    {
        _window = window;
        _library = library;
        _menu.Opening += (_, _) =>
        {
            _notifications.Checked = library.Data.Notifications;
            _sound.Checked = library.Data.Chime;
            _minimize.Checked = library.Data.MinimizeToTray;
        };
        _notifications.Click += (_, _) => SavePreferences();
        _sound.Click += (_, _) => SavePreferences();
        _minimize.Click += (_, _) => SavePreferences();
        _screen = screen;
        _menu.Items.Add("Show Selkie", null, (_, _) => Restore());
        _menu.Items.Add("Hide to tray", null, (_, _) => _window.Hide());
        _menu.Items.Add(_minimize);
        _menu.Items.Add(_notifications);
        _menu.Items.Add(_sound);
        _menu.Items.Add("Check for updates", null, async (_, _) => await updates.CheckAsync(interactive: true));
        _menu.Items.Add("Exit Selkie", null, (_, _) => _window.Close());
        _icon.Icon = _trayImage;
        _icon.ContextMenuStrip = _menu;
        _icon.DoubleClick += (_, _) => Restore();
        _icon.BalloonTipClicked += (_, _) =>
        {
            Restore();
            if (_last != null && _window.IsEnabled) _screen.OpenAlert(_last);
        };
        _icon.Visible = visible;
        _window.StateChanged += OnStateChanged;
        _screen.Attention += Notify;
    }

    private async void SavePreferences()
    {
        _library.Data.MinimizeToTray = _minimize.Checked;
        _library.Data.Notifications = _notifications.Checked;
        _library.Data.Chime = _sound.Checked;
        try { await _library.SaveAsync(); }
        catch (Exception error) { DesktopDialogs.Notify(error.Message, "Selkie", _window); }
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_window.WindowState != WindowState.Minimized) _restoreState = _window.WindowState;
        else if (_library.Data.MinimizeToTray) _window.Hide();
    }

    internal void Restore()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = _restoreState;
        if (_window.ShowActivated) _window.Activate();
    }

    /// <inheritdoc/>
    public void Notify(TaskAlert alert)
    {
        if (!_library.Data.Notifications) return;
        _last = alert;
        _icon.ShowBalloonTip(DISPLAY_MILLISECONDS, $"Selkie · {alert.Status}",
            $"{alert.Project.Name} — {alert.Item.Title}", Forms.ToolTipIcon.Info);
        if (_library.Data.Chime) System.Media.SystemSounds.Asterisk.Play();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _screen.Attention -= Notify;
        _window.StateChanged -= OnStateChanged;
        _icon.Dispose();
        _trayImage.Dispose();
        _menu.Dispose();
    }

    internal static Icon LoadIcon()
    {
        var path = new Uri("/Selkie.App;component/Assets/selkie-shell.ico", UriKind.Relative);
        using var stream = Application.GetResourceStream(path).Stream;
        using var source = new Icon(stream, Forms.SystemInformation.SmallIconSize);
        return (Icon)source.Clone();
    }

    private readonly Icon _trayImage = LoadIcon();
    private const int DISPLAY_MILLISECONDS = 6000;
    private readonly IWorkspaceLibrary _library;
    private readonly Window _window;
    private readonly IBoardScreen _screen;
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.ToolStripMenuItem _minimize = new("Minimize to tray") { CheckOnClick = true };
    private readonly Forms.ToolStripMenuItem _notifications = new("Show notifications")
        { CheckOnClick = true, Checked = true };
    private readonly Forms.ToolStripMenuItem _sound = new("Play a chime") { CheckOnClick = true };
    private readonly Forms.NotifyIcon _icon = new() { Text = "Selkie" };
    private WindowState _restoreState = WindowState.Normal;
    private TaskAlert? _last;
}
