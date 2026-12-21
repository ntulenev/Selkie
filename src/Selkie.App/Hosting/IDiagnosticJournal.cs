using Microsoft.Extensions.Logging;

namespace Selkie.App.Hosting;

/// <summary>
/// Records local diagnostics and exports the retained journal.
/// </summary>
internal interface IDiagnosticJournal : ILoggerProvider
{
    /// <summary>
    /// Records diagnostic metadata without the original message.
    /// </summary>
    /// <param name="category">
    /// Component or operation.
    /// </param>
    /// <param name="severity">
    /// Event severity.
    /// </param>
    /// <param name="error">
    /// Optional failure metadata.
    /// </param>
    /// <param name="eventId">
    /// Logging event identifier.
    /// </param>
    void Record(string category, string severity, Exception? error = null, int eventId = 0);

    /// <summary>
    /// Exports local diagnostic files to a new archive.
    /// </summary>
    /// <param name="path">
    /// Destination ZIP file.
    /// </param>
    void Export(string path);
}
