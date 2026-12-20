using System.IO;
using System.IO.Compression;
using Microsoft.Extensions.Options;
using Selkie.Persistence;

namespace Selkie.App.Hosting;

/// <summary>
/// Creates local backups and stages validated restores for the next exclusive startup.
/// </summary>
internal sealed class WorkspaceArchive
{
    /// <summary>
    /// Resolves the managed files relative to the board.
    /// </summary>
    /// <param name="options">
    /// Configured board path.
    /// </param>
    /// <param name="journal">
    /// Local recovery diagnostics.
    /// </param>
    public WorkspaceArchive(IOptions<StorageOptions> options, DiagnosticJournal journal)
    {
        _board = options.Value.FilePath;
        _root = Path.GetDirectoryName(_board)!;
        _settings = Path.ChangeExtension(_board, "workspace.json");
        _screens = Path.ChangeExtension(_board, "workspace.screenshots");
        _pending = _board + ".restore.zip";
        Journal = journal;
    }

    internal void Backup(string path)
    {
        if (File.Exists(path)) throw new IOException("Choose a new backup filename.");
        var temp = Directory.CreateTempSubdirectory("selkie-export-");
        try
        {
            var database = Path.Combine(temp.FullName, DATABASE);
            DatabaseSnapshot.Copy(_board, database);
            var settings = Path.Combine(temp.FullName, SETTINGS);
            File.Copy(_settings, settings);
            var zipped = Path.Combine(temp.FullName, "backup.zip");
            using (var zip = ZipFile.Open(zipped, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(database, DATABASE);
                zip.CreateEntryFromFile(settings, SETTINGS);
                if (Directory.Exists(_screens))
                {
                    RequireRegular(_screens);
                    var library = WorkspaceLibrary.ReadValidated(settings);
                    var store = new SqliteStore(Options.Create(new StorageOptions { FilePath = database }));
                    var ideas = store.Projects().SelectMany(project => store.Ideas(project.Id));
                    var keep = Presentation.AttachmentReferences.Paths(library, store.Tasks(), ideas);
                    foreach (var file in Directory.EnumerateFiles(_screens, "Screenshot-*.png"))
                    {
                        if (!keep.Contains(file)) continue;
                        RequireRegular(file);
                        zip.CreateEntryFromFile(file, Path.GetFileName(file));
                    }
                }
            }
            using (var created = ZipFile.OpenRead(zipped))
                if (created.Entries.Sum(entry => entry.Length) > MAX_BYTES)
                    throw new InvalidDataException("Backup exceeds the 4 GiB restore limit.");
            File.Move(zipped, path);
        }
        finally { temp.Delete(true); }
    }

    internal void Stage(string path)
    {
        var temp = Directory.CreateTempSubdirectory("selkie-validate-");
        try
        {
            var copy = Path.Combine(temp.FullName, "candidate.zip");
            File.Copy(path, copy);
            Extract(copy, temp.FullName);
            File.Move(copy, _pending, true);
        }
        finally { temp.Delete(true); }
    }

    internal void Cancel() => File.Delete(_pending);

    internal void ApplyPending()
    {
        if (!Pending) return;
        var temp = Directory.CreateTempSubdirectory("selkie-import-");
        var previous = Path.Combine(_root, $"before-restore-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");
        try
        {
            Extract(_pending, temp.FullName);
            Backup(previous);
            Directory.CreateDirectory(_screens);
            RequireRegular(_screens);
            foreach (var file in Directory.EnumerateFiles(temp.FullName, "Screenshot-*.png"))
            {
                var target = Path.Combine(_screens, Path.GetFileName(file));
                if (File.Exists(target))
                {
                    RequireRegular(target);
                    if (!File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(target)))
                        throw new InvalidDataException("Conflicting screenshot in this workspace.");
                }
                else File.Copy(file, target);
            }
            var old = Path.Combine(temp.FullName, "original.json");
            File.Copy(_settings, old);
            File.Move(Path.Combine(temp.FullName, SETTINGS), _settings, true);
            try { DatabaseSnapshot.Copy(Path.Combine(temp.FullName, DATABASE), _board); }
            catch
            {
                File.Copy(old, _settings, true);
                throw;
            }
            File.Delete(_pending);
            Journal.Record("Restore", "Completed");
        }
        catch (Exception error)
        {
            Journal.Record("Restore", "Error", error);
            if (File.Exists(_pending)) File.Move(_pending, _pending + $".{Guid.NewGuid():N}.failed");
            throw;
        }
        finally { temp.Delete(true); }
    }

    private static void Extract(string source, string directory)
    {
        using var zip = ZipFile.OpenRead(source);
        var remaining = MAX_BYTES;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var file = entry.FullName;
            if (file is not (DATABASE or SETTINGS) &&
                !(file.StartsWith(PREFIX, StringComparison.Ordinal) && file.EndsWith(SUFFIX, StringComparison.Ordinal)
                    && Guid.TryParseExact(file[PREFIX.Length..^SUFFIX.Length], "N", out _) &&
                    file.Length == PREFIX.Length + GUID_LENGTH + SUFFIX.Length))
                throw new InvalidDataException("Unexpected file in Selkie backup.");
            if (!names.Add(file) || entry.Length > remaining || file.StartsWith(PREFIX, StringComparison.Ordinal) &&
                entry.Length > Models.Board.TaskAttachment.MAX_BYTES)
                throw new InvalidDataException("Duplicate or oversized backup entry.");
            remaining -= entry.Length;
            entry.ExtractToFile(Path.Combine(directory, file));
        }
        if (!names.Contains(DATABASE) || !names.Contains(SETTINGS))
            throw new InvalidDataException("Backup must include the database and workspace settings.");
        var path = Path.Combine(directory, DATABASE);
        DatabaseSnapshot.Validate(path);
        try { WorkspaceLibrary.ReadValidated(Path.Combine(directory, SETTINGS)); }
        catch (Exception error) when (error is System.Text.Json.JsonException or ArgumentException)
        {
            throw new InvalidDataException("Invalid workspace.", error);
        }
    }

    private static void RequireRegular(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Linked screenshot locations are unsupported.");
    }

    internal DiagnosticJournal Journal { get; }
    internal bool Pending => File.Exists(_pending);

    private const string DATABASE = "board.db";
    private const string SETTINGS = "board.workspace.json";
    private const string PREFIX = "Screenshot-";
    private const string SUFFIX = ".png";
    private const int GUID_LENGTH = 32;
    private const long MAX_BYTES = 4L * 1024 * 1024 * 1024;
    private readonly string _board;
    private readonly string _root;
    private readonly string _settings;
    private readonly string _screens;
    private readonly string _pending;
}
