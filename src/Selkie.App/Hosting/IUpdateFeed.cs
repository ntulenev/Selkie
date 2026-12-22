namespace Selkie.App.Hosting;

/// <summary>
/// Describes one update check and its optional download.
/// </summary>
internal interface IUpdateFeed
{
    bool IsInstalled { get; }
    bool PendingRestart { get; }

    /// <summary>
    /// Checks for a newer installable release and remembers the result.
    /// </summary>
    Task<bool> CheckAsync();

    /// <summary>
    /// Downloads the selected release for a future launch.
    /// </summary>
    /// <param name="token">
    /// Cancels the download when the desktop host closes.
    /// </param>
    Task DownloadAsync(CancellationToken token);
}
