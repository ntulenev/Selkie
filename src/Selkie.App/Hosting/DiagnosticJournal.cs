using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Persistence;

namespace Selkie.App.Hosting;

/// <summary>
/// Keeps a short local diagnostic journal without exception messages, user prompts or file paths.
/// </summary>
internal sealed class DiagnosticJournal : IDiagnosticJournal
{
    /// <summary>
    /// Locates diagnostic files beside the configured board.
    /// </summary>
    /// <param name="options">
    /// Validated storage settings.
    /// </param>
    public DiagnosticJournal(IOptions<StorageOptions> options)
    {
        DirectoryPath = Path.Combine(Path.GetDirectoryName(options.Value.FilePath)!, "diagnostics");
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName) => new DiagnosticSink(this, categoryName);

    /// <inheritdoc/>
    public void Dispose() { }

    /// <inheritdoc/>
    public void Record(string category, string severity, Exception? error = null, int eventId = 0)
    {
        try
        {
            lock (_gate)
            {
                Directory.CreateDirectory(DirectoryPath);
                var time = DateTime.UtcNow;
                var day = time.Date;
                if (_lastDay != day)
                {
                    _lastDay = day;
                    foreach (var file in Directory.EnumerateFiles(DirectoryPath, PATTERN))
                        if (File.GetLastWriteTimeUtc(file) < day.AddDays(-DAYS)) File.Delete(file);
                }
                var path = Path.Combine(DirectoryPath, $"selkie-{time:yyyyMMdd}.jsonl");
                var record = new
                {
                    time, version = typeof(App).Assembly.GetName().Version?.ToString(),
                    category, severity, eventId, exception = error?.GetBaseException().GetType().FullName,
                    stack = error == null ? null : new StackTrace(error.GetBaseException(), false).GetFrames()
                        .Take(FRAMES).Select(f => f.GetMethod())
                        .Select(method => $"{method?.DeclaringType?.FullName}.{method?.Name}")
                };
                File.AppendAllText(path, JsonSerializer.Serialize(record) + Environment.NewLine);
            }
        }
        catch (Exception) { /* Diagnostics must never replace the original failure. */ }
    }

    /// <inheritdoc/>
    public void Export(string path)
    {
        lock (_gate)
        {
            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var file in Directory.EnumerateFiles(DirectoryPath, PATTERN))
                archive.CreateEntryFromFile(file, Path.GetFileName(file));
        }
    }

    internal string DirectoryPath { get; }

    private const int DAYS = 14;
    private const int FRAMES = 20;
    private const string PATTERN = "selkie-????????.jsonl";
    private readonly object _gate = new();
    private DateTime _lastDay;
}
