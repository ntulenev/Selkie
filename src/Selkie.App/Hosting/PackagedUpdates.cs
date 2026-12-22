using Velopack;
using Velopack.Sources;

namespace Selkie.App.Hosting;

/// <summary>
/// Keeps the selected Velopack release tied to the manager that discovered it.
/// </summary>
internal sealed class PackagedUpdates : IUpdateFeed
{
    /// <inheritdoc/>
    public async Task<bool> CheckAsync()
    {
        _update = await _manager.CheckForUpdatesAsync();
        return _update != null;
    }

    /// <inheritdoc/>
    public Task DownloadAsync(CancellationToken token) =>
        _manager.DownloadUpdatesAsync(_update ?? throw new InvalidOperationException("No update selected."), null, token);

    public bool IsInstalled => _manager.IsInstalled;
    public bool PendingRestart => _manager.UpdatePendingRestart != null;

    private const string Repository = "https://github.com/ntulenev/Selkie";
    private readonly UpdateManager _manager = new(new GithubSource(Repository, null, false));
    private UpdateInfo? _update;
}
