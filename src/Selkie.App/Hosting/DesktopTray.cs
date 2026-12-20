using System.Drawing;
using System.Windows;
using Selkie.Presentation;
using Forms = System.Windows.Forms;

namespace Selkie.App.Hosting;

/// <summary>
/// Owns the Windows notification icon and restores the board without interrupting agent sessions.
/// </summary>
internal sealed class DesktopTray : IDisposable
{
    internal DesktopTray(Window window, IBoardScreen screen)
    {
        _window = window;
        _screen = screen;
        _menu.Items.Add("Show Selkie", null, (_, _) => Restore());
        _menu.Items.Add("Hide to tray", null, (_, _) => _window.Hide());
        _menu.Items.Add(_minimize);
        _menu.Items.Add(_notifications);
        _menu.Items.Add(_sound);
        _menu.Items.Add("Exit Selkie", null, (_, _) => _window.Close());
        _icon.ContextMenuStrip = _menu;
        _icon.DoubleClick += (_, _) => Restore();
        _icon.BalloonTipClicked += (_, _) =>
        {
            Restore();
            if (_last != null && _window.IsEnabled) _screen.OpenAlert(_last);
        };
        _icon.Visible = true;
        _window.StateChanged += OnStateChanged;
        _screen.Attention += Notify;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_window.WindowState != WindowState.Minimized) _restoreState = _window.WindowState;
        else if (_minimize.Checked) _window.Hide();
    }

    private void Restore()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = _restoreState;
        _window.Activate();
    }

    private void Notify(TaskAlert alert)
    {
        if (!_notifications.Checked) return;
        _last = alert;
        _icon.ShowBalloonTip(DISPLAY_MILLISECONDS, $"Selkie · {alert.Status}",
            $"{alert.Project.Name} — {alert.Item.Title}", Forms.ToolTipIcon.Info);
        if (_sound.Checked) System.Media.SystemSounds.Asterisk.Play();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _screen.Attention -= Notify;
        _window.StateChanged -= OnStateChanged;
        _icon.Dispose();
        _menu.Dispose();
    }

    private const int DISPLAY_MILLISECONDS = 6000;
    private readonly Window _window;
    private readonly IBoardScreen _screen;
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.ToolStripMenuItem _minimize = new("Minimize to tray") { CheckOnClick = true };
    private readonly Forms.ToolStripMenuItem _notifications = new("Show notifications")
        { CheckOnClick = true, Checked = true };
    private readonly Forms.ToolStripMenuItem _sound = new("Play a chime") { CheckOnClick = true };
    private readonly Forms.NotifyIcon _icon = new() { Text = "Selkie", Icon = SystemIcons.Application };
    private WindowState _restoreState = WindowState.Normal;
    private TaskAlert? _last;
}
