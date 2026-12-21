namespace Selkie.App.Hosting;

/// <summary>
/// Checks for packaged updates without interrupting the current board.
/// </summary>
internal interface IDesktopUpdates
{
    /// <summary>
    /// Checks the configured release feed and downloads an available update.
    /// </summary>
    /// <param name="interactive">
    /// Whether to show progress and errors to the operator.
    /// </param>
    Task CheckAsync(bool interactive);
}
