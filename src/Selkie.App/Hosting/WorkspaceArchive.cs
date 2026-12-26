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
        _rollback = _pending + ".rollback";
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
            var images = ReadManifest(temp.FullName, out _, recovery: incoming != null);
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
    public bool Stage(string path, Func<RestorePreview, bool> confirm)
    {
        ArgumentNullException.ThrowIfNull(confirm);
        RequireIdle();
        var temp = Directory.CreateTempSubdirectory("selkie-validate-");
        try
        {
            var copy = Path.Combine(temp.FullName, "candidate.zip");
            File.Copy(path, copy);
            var images = Extract(copy, temp.FullName, out var preview);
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
            if (!confirm(preview)) return false;
            File.Move(copy, _pending, true);
            return true;
        }
        finally { temp.Delete(true); }
    }

    /// <inheritdoc/>
    public void Cancel()
    {
        RequireIdle();
        File.Delete(_pending);
    }

    private void RequireIdle()
    {
        if (File.Exists(_rollback)) throw new InvalidOperationException("Restart Selkie to finish recovery first.");
    }

    /// <inheritdoc/>
    public void ApplyPending()
    {
        RecoverInterruptedRestore();
        if (!File.Exists(_pending)) return;
        var temp = Directory.CreateTempSubdirectory("selkie-import-");
        try
        {
            var images = Extract(_pending, temp.FullName, out _);
            var safety = SafetyPath();
            PrepareBackup(safety, temp.FullName);
            InstallImages(temp.FullName, images);
            // Rename on the board volume before changing either live file.
            File.Move(safety, _rollback);
            ReplaceWorkspace(temp.FullName);
            File.Delete(_pending);
            File.Move(_rollback, safety);
            _journal.Record("Restore", "Completed");
        }
        catch (Exception error)
        {
            _journal.Record("Restore", "Error", error);
            RecoverInterruptedRestore();
            if (File.Exists(_pending)) File.Move(_pending, _pending + $".{Guid.NewGuid():N}.failed");
            throw;
        }
        finally { temp.Delete(true); }
    }

    private string SafetyPath() =>
        Path.Combine(_root, $"before-restore-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");

    private void RecoverInterruptedRestore()
    {
        if (!File.Exists(_rollback)) return;
        RequireRegular(_rollback);
        // Deleting the pending ZIP commits the pair. After that only the safety archive needs renaming.
        if (File.Exists(_pending))
        {
            var temp = Directory.CreateTempSubdirectory("selkie-recovery-");
            try
            {
                var images = Extract(_rollback, temp.FullName, out _);
                InstallImages(temp.FullName, images);
                ReplaceWorkspace(temp.FullName);
                _journal.Record("Restore", "Rolled back interrupted restore");
            }
            finally { temp.Delete(true); }
        }
        File.Move(_rollback, SafetyPath());
    }

    private void ReplaceWorkspace(string directory)
    {
        var staging = _settings + $".{Guid.NewGuid():N}.tmp";
        File.Copy(Path.Combine(directory, SETTINGS), staging);
        try { File.Move(staging, _settings, true); }
        finally { File.Delete(staging); }
        DatabaseSnapshot.Copy(Path.Combine(directory, DATABASE), _board);
    }

    private void InstallImages(string directory, IReadOnlyCollection<TaskAttachment> images)
    {
        Directory.CreateDirectory(_screens);
        RequireRegular(_screens);
        foreach (var image in images)
        {
            var target = Path.Combine(_screens, image.Name);
            if (File.Exists(target))
            {
                ReadImage(_screens, image);
                continue;
            }
            var staging = target + $".{Guid.NewGuid():N}.tmp";
            File.Copy(Path.Combine(directory, image.Name), staging);
            try { File.Move(staging, target); }
            finally { File.Delete(staging); }
        }
    }

    private IReadOnlyCollection<TaskAttachment> Extract(string source, string directory,
        out RestorePreview preview)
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
        var images = ReadManifest(directory, out preview, recovery: source == _rollback);
        foreach (var image in images) ReadImage(directory, image);
        return images;
    }

    private IReadOnlyCollection<TaskAttachment> ReadManifest(string directory, out RestorePreview preview, bool recovery)
    {
        var path = Path.Combine(directory, DATABASE);
        var (tasks, ideas) = recovery ? DatabaseSnapshot.ReadForRecovery(path) : DatabaseSnapshot.Validate(path);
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
        preview = new RestorePreview(tasks.Count, ideas.Count,
            workspace.Drafts.Count + workspace.ReviewDrafts.Count, images.Count);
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

    public bool Pending => File.Exists(_pending) || File.Exists(_rollback);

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
    private readonly string _rollback;
}
