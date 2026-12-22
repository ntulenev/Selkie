using System.Windows;
using Microsoft.Extensions.Logging;
using Selkie.App.Views;

namespace Selkie.App.Hosting;

/// <summary>
/// Downloads stable releases for the next launch without interrupting active sessions.
/// </summary>
internal sealed class DesktopUpdates : IDesktopUpdates, IDisposable
{
    /// <summary>
    /// Connects update diagnostics to the desktop log.
    /// </summary>
    /// <param name="logger">
    /// Required update diagnostics.
    /// </param>
    public DesktopUpdates(ILogger<DesktopUpdates> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    internal DesktopUpdates(ILogger<DesktopUpdates> logger, IUpdateFeed feed, Action<string> notify)
        : this(logger)
    {
        _feed = () => feed;
        _notify = notify;
    }

    /// <inheritdoc/>
    public async Task CheckAsync(bool interactive)
    {
        if (_busy || _stop.IsCancellationRequested) return;
        _busy = true;
        try
        {
            var manager = _feed();
            if (!manager.IsInstalled)
            {
                Report("Use the packaged Windows app to receive updates.");
                return;
            }
            if (manager.PendingRestart)
            {
                Report("An update is ready for the next launch.");
                return;
            }
            var token = _stop.Token;
            var available = await manager.CheckAsync();
            token.ThrowIfCancellationRequested();
            if (!available)
            {
                Report("Selkie is up to date.");
                return;
            }
            await manager.DownloadAsync(token);
            Report("The update is ready. Close Selkie and reopen it when your tasks are finished.");
        }
        catch (Exception error)
        {
            if (_stop.IsCancellationRequested) return;
            _logger.LogWarning(error, "Unable to update Selkie");
            Report($"Could not check for updates. {error.GetBaseException().Message}");
        }
        finally { _busy = false; }

        void Report(string message)
        {
            if (interactive && !_stop.IsCancellationRequested)
                _notify(message);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }

    private readonly Func<IUpdateFeed> _feed = () => new PackagedUpdates();
    private readonly Action<string> _notify = message =>
        DesktopDialogs.Notify(message, "Selkie updates", image: MessageBoxImage.Information);
    private readonly CancellationTokenSource _stop = new();
    private readonly ILogger<DesktopUpdates> _logger;
    private bool _busy;
}
