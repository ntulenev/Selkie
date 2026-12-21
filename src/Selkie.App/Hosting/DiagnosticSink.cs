using Microsoft.Extensions.Logging;

namespace Selkie.App.Hosting;

/// <summary>
/// Captures warning metadata without rendering message templates or scope state.
/// </summary>
/// <param name="journal">
/// Private local journal.
/// </param>
/// <param name="category">
/// Source component.
/// </param>
internal sealed class DiagnosticSink(IDiagnosticJournal journal, string category) : ILogger
{
    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and < LogLevel.None;

    /// <inheritdoc/>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel)) journal.Record(category, logLevel.ToString(), exception, eventId.Id);
    }
}
