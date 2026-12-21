using System.IO;
using System.IO.Compression;
using Microsoft.Extensions.Options;
using Selkie.Models.Board;
using Selkie.Presentation;
using Selkie.Persistence;

namespace Selkie.App.Hosting;

/// <summary>
/// Creates local backups and stages validated restores for the next exclusive startup.
/// </summary>
internal sealed class WorkspaceArchive : IWorkspaceArchive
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
    public WorkspaceArchive(IOptions<StorageOptions> options, IDiagnosticJournal journal)
    {
        _board = options.Value.FilePath;
        _root = Path.GetDirectoryName(_board)!;
        _settings = Path.ChangeExtension(_board, "workspace.json");
        _screens = Path.ChangeExtension(_board, "workspace.screenshots");
        _pending = _board + ".restore.zip";
        ArgumentNullException.ThrowIfNull(journal);
        _journal = journal;
    }

    /// <inheritdoc/>
    public void Backup(string path) => PrepareBackup(path, null);

    /// <inheritdoc/>
    public void Rotate(int keep)
    {
        if (keep is < 1 or > WorkspaceData.MaximumBackups || !File.Exists(_settings)) return;
        var folder = Directory.CreateDirectory(Path.Combine(_root, "Daily"));
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Unexpected backup link.");
        var prefix = Path.GetFileName(_board) + "-";
        var file = Path.Combine(folder.FullName, $"{prefix}{DateTime.UtcNow:yyyyMMdd}.zip");
        if (!File.Exists(file)) Backup(file);
        foreach (var old in folder.EnumerateFiles(prefix + "????????.zip")
            .Where(f => DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(f.Name)[prefix.Length..],
                "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _))
            .OrderByDescending(f => f.Name).Skip(keep))
            old.Delete();
    }

    private void PrepareBackup(string? destination, string? incoming)
    {
        if (File.Exists(destination)) throw new IOException("Choose a new backup filename.");
        var temp = Directory.CreateTempSubdirectory("selkie-export-");
        try
        {
            var database = Path.Combine(temp.FullName, DATABASE);
            DatabaseSnapshot.Copy(_board, database);
            var settings = Path.Combine(temp.FullName, SETTINGS);
            File.Copy(_settings, settings);
            var images = ReadManifest(temp.FullName);
            var zipped = Path.Combine(temp.FullName, "backup.zip");
            var size = new FileInfo(database).Length + new FileInfo(settings).Length;
            // Staging checks the same snapshot and image bytes without compressing a second archive.
            using (var zip = destination == null ? null : ZipFile.Open(zipped, ZipArchiveMode.Create))
            {
                zip?.CreateEntryFromFile(database, DATABASE);
                zip?.CreateEntryFromFile(settings, SETTINGS);
                foreach (var image in images)
                {
                    var folder = incoming != null && !File.Exists(image.Path) ? incoming : _screens;
                    var bytes = ReadImage(folder, image);
                    size += bytes.Length;
                    if (zip == null) continue;
                    using var entry = zip.CreateEntry(image.Name).Open();
                    entry.Write(bytes);
                }
            }
            if (size > MAX_BYTES) throw new InvalidDataException("Backup exceeds the 4 GiB restore limit.");
            if (destination == null) return;
            using (var created = ZipFile.OpenRead(zipped))
                if (created.Entries.Sum(entry => entry.Length) != size)
                    throw new InvalidDataException("Backup size does not match the workspace snapshot.");
            File.Move(zipped, destination);
        }
        finally { temp.Delete(true); }
    }

    /// <inheritdoc/>
    public void Stage(string path)
    {
        var temp = Directory.CreateTempSubdirectory("selkie-validate-");
        try
        {
            var copy = Path.Combine(temp.FullName, "candidate.zip");
            File.Copy(path, copy);
            var images = Extract(copy, temp.FullName);
            try
            {
                PrepareBackup(null, temp.FullName);
                foreach (var image in images)
                    if (File.Exists(Path.Combine(_screens, image.Name))) ReadImage(_screens, image);
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException(
                    $"Restore blocked by the current workspace. {error.Message} Repair it before retrying.", error);
            }
            File.Move(copy, _pending, true);
        }
        finally { temp.Delete(true); }
    }

    /// <inheritdoc/>
    public void Cancel() => File.Delete(_pending);

    /// <inheritdoc/>
    public void ApplyPending()
    {
        if (!Pending) return;
        var temp = Directory.CreateTempSubdirectory("selkie-import-");
        var previous = Path.Combine(_root, $"before-restore-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");
        try
        {
            var images = Extract(_pending, temp.FullName);
            PrepareBackup(previous, temp.FullName);
            Directory.CreateDirectory(_screens);
            RequireRegular(_screens);
            foreach (var image in images)
            {
                var file = Path.Combine(temp.FullName, image.Name);
                var target = Path.Combine(_screens, image.Name);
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
            _journal.Record("Restore", "Completed");
        }
        catch (Exception error)
        {
            _journal.Record("Restore", "Error", error);
            if (File.Exists(_pending)) File.Move(_pending, _pending + $".{Guid.NewGuid():N}.failed");
            throw;
        }
        finally { temp.Delete(true); }
    }

    private IReadOnlyCollection<TaskAttachment> Extract(string source, string directory)
    {
        using var zip = ZipFile.OpenRead(source);
        var remaining = MAX_BYTES;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var file = entry.FullName;
            if (file is not (DATABASE or SETTINGS) && !ManagedName(file))
                throw new InvalidDataException("Unexpected file in Selkie backup.");
            if (!names.Add(file) || entry.Length > remaining || file.StartsWith(PREFIX, StringComparison.Ordinal) &&
                entry.Length > Models.Board.TaskAttachment.MAX_BYTES)
                throw new InvalidDataException("Duplicate or oversized backup entry.");
            remaining -= entry.Length;
            entry.ExtractToFile(Path.Combine(directory, file));
        }
        if (!names.Contains(DATABASE) || !names.Contains(SETTINGS))
            throw new InvalidDataException("Backup must include the database and workspace settings.");
        var images = ReadManifest(directory);
        foreach (var image in images) ReadImage(directory, image);
        return images;
    }

    private IReadOnlyCollection<TaskAttachment> ReadManifest(string directory)
    {
        var (tasks, ideas) = DatabaseSnapshot.Validate(Path.Combine(directory, DATABASE));
        WorkspaceData workspace;
        try { workspace = WorkspaceLibrary.ReadValidated(Path.Combine(directory, SETTINGS)); }
        catch (Exception error) when (error is System.Text.Json.JsonException or ArgumentException)
        {
            throw new InvalidDataException("Invalid workspace.", error);
        }
        var images = new Dictionary<string, TaskAttachment>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in AttachmentReferences.All(workspace, tasks, ideas))
        {
            if (!string.Equals(Path.GetDirectoryName(file.Path), _screens, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!ManagedName(file.Name) || !images.TryAdd(file.Name, file) && images[file.Name].Digest != file.Digest)
                throw new InvalidDataException($"Invalid or conflicting screenshot reference: {file.Name}");
        }
        return images.Values;
    }

    private static bool ManagedName(string file) =>
        file.Length == PREFIX.Length + GUID_LENGTH + SUFFIX.Length &&
        file.StartsWith(PREFIX, StringComparison.Ordinal) && file.EndsWith(SUFFIX, StringComparison.Ordinal) &&
        Guid.TryParseExact(file[PREFIX.Length..^SUFFIX.Length], "N", out _);

    private static byte[] ReadImage(string directory, TaskAttachment image)
    {
        var path = Path.Combine(directory, image.Name);
        if (!File.Exists(path)) throw new InvalidDataException($"Missing screenshot: {image.Name}");
        RequireRegular(directory);
        RequireRegular(path);
        using var stream = File.OpenRead(path);
        if (stream.Length > TaskAttachment.MAX_BYTES) throw new InvalidDataException("Screenshot is too large.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        image.Verify(bytes);
        return bytes;
    }

    private static void RequireRegular(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Linked screenshot locations are unsupported.");
    }

    /// <inheritdoc/>
    public void ExportDiagnostics(string path) => _journal.Export(path);

    public bool Pending => File.Exists(_pending);

    private const string DATABASE = "board.db";
    private const string SETTINGS = "board.workspace.json";
    private const string PREFIX = "Screenshot-";
    private const string SUFFIX = ".png";
    private const int GUID_LENGTH = 32;
    private const long MAX_BYTES = 4L * 1024 * 1024 * 1024;
    private readonly IDiagnosticJournal _journal;
    private readonly string _board;
    private readonly string _root;
    private readonly string _settings;
    private readonly string _screens;
    private readonly string _pending;
}
