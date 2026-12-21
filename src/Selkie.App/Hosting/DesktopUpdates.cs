using System.Windows;
using Microsoft.Extensions.Logging;
using Selkie.App.Views;
using Velopack;
using Velopack.Sources;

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

    /// <inheritdoc/>
    public async Task CheckAsync(bool interactive)
    {
        if (_busy || _stop.IsCancellationRequested) return;
        _busy = true;
        try
        {
            var manager = new UpdateManager(new GithubSource(REPOSITORY, null, false));
            if (!manager.IsInstalled)
            {
                Report("Use the packaged Windows app to receive updates.");
                return;
            }
            if (manager.UpdatePendingRestart != null)
            {
                Report("An update is ready for the next launch.");
                return;
            }
            var update = await manager.CheckForUpdatesAsync();
            _stop.Token.ThrowIfCancellationRequested();
            if (update == null)
            {
                Report("Selkie is up to date.");
                return;
            }
            await manager.DownloadUpdatesAsync(update, null, _stop.Token);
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
                DesktopDialogs.Notify(message, "Selkie updates", image: MessageBoxImage.Information);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }

    private const string REPOSITORY = "https://github.com/ntulenev/Selkie";
    private readonly CancellationTokenSource _stop = new();
    private readonly ILogger<DesktopUpdates> _logger;
    private bool _busy;
}
