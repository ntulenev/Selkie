namespace Selkie.Presentation;

/// <summary>
/// Runs blocking SQLite operations outside the desktop dispatcher.
/// </summary>
public interface IBoardWorker
{
    /// <summary>
    /// Schedules one complete operation and returns its result to the awaiting caller.
    /// </summary>
    /// <typeparam name="T">
    /// Return type of the operation.
    /// </typeparam>
    /// <param name="operation">
    /// Work that only touches thread-safe services and immutable snapshots.
    /// </param>
    Task<T> RunAsync<T>(Func<T> operation);
}
