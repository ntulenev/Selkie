using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Dispatches blocking SQLite calls, including native reads, to the thread pool.
/// </summary>
internal sealed class BoardWorker : IBoardWorker
{
    /// <inheritdoc/>
    public Task<T> RunAsync<T>(Func<T> operation) => Task.Run(operation);
}
