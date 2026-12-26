using Selkie.Models.Board;
using Selkie.Models.Ideas;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Selkie.Persistence;

/// <summary>
/// Creates consistent SQLite snapshots and validates staged copies without opening the live board for writes.
/// </summary>
public static class DatabaseSnapshot
{
    /// <summary>
    /// Copies all committed pages including WAL contents using the native SQLite backup API.
    /// </summary>
    /// <param name="source">
    /// Existing board or staged database.
    /// </param>
    /// <param name="destination">
    /// Target database to replace transactionally.
    /// </param>
    public static void Copy(string source, string destination)
    {
        using var input = Open(source, SqliteOpenMode.ReadOnly);
        using var output = Open(destination, SqliteOpenMode.ReadWriteCreate);
        input.BackupDatabase(output);
    }

    /// <summary>
    /// Verifies and upgrades only the isolated candidate before restoration.
    /// </summary>
    /// <param name="path">
    /// Path of the extracted candidate.
    /// </param>
    public static (IReadOnlyList<WorkItem> Tasks, IReadOnlyList<Idea> Ideas) Validate(string path) =>
        Read(path, checkHistory: true);

    /// <summary>
    /// Reads the local rollback copy even when damaged history prompted the restore.
    /// </summary>
    /// <param name="path">
    /// Isolated snapshot of the workspace being replaced.
    /// </param>
    public static (IReadOnlyList<WorkItem> Tasks, IReadOnlyList<Idea> Ideas) ReadForRecovery(string path) =>
        Read(path, checkHistory: false);

    private static (IReadOnlyList<WorkItem>, IReadOnlyList<Idea>) Read(string path, bool checkHistory)
    {
        try { return ReadValidated(path, checkHistory); }
        catch (Exception error) when (error is ArgumentException or System.Text.Json.JsonException or
            InvalidOperationException or FormatException or SqliteException)
        {
            throw new InvalidDataException("Invalid board data. " + error.Message, error);
        }
    }

    private static (IReadOnlyList<WorkItem>, IReadOnlyList<Idea>) ReadValidated(string path, bool checkHistory)
    {
        using (var input = Open(path, SqliteOpenMode.ReadOnly))
        {
            using var command = input.CreateCommand();
            command.CommandText = "PRAGMA integrity_check";
            if (command.ExecuteScalar() as string != "ok") throw new InvalidDataException("Invalid SQLite file.");
            command.CommandText = "PRAGMA foreign_key_check";
            if (command.ExecuteScalar() != null) throw new InvalidDataException("Invalid task ownership.");
            command.CommandText = """
                SELECT COUNT(*) FROM sqlite_schema WHERE type='table' AND name IN ('Project','WorkItem','Entry')
                """;
            if (Convert.ToInt32(command.ExecuteScalar()) != TABLES)
                throw new InvalidDataException("Not a Selkie board.");
        }
        var store = new SqliteStore(Options.Create(new StorageOptions { FilePath = path }));
        if (checkHistory) ValidateHistory(path);
        store.ValidateCharges();
        var projects = store.Projects();
        foreach (var project in projects) project.ValidateScheduling();
        var owners = projects.Select(project => project.Id).ToHashSet();
        var tasks = store.Tasks();
        foreach (var task in tasks)
        {
            if (!owners.Contains(task.ProjectId)) throw new InvalidDataException("Missing project.");
            if (!Enum.IsDefined(task.Stage) || !Enum.IsDefined(task.Block) || !Enum.IsDefined(task.Priority) ||
                task.Attachments.IsDefault || task.FollowUpFiles.IsDefault || task.Dependencies.IsDefault)
                throw new InvalidDataException("Invalid task state.");
            TaskAttachment.ValidateSet(task.Attachments);
            TaskAttachment.ValidateSet(task.FollowUpFiles, imagesOnly: true);
            task.Workflow?.Validate();
        }
        TaskDependencies.Validate(tasks);
        var ideas = store.AllIdeas();
        foreach (var idea in ideas)
        {
            if (!owners.Contains(idea.ProjectId) || idea.Revision < 1 || idea.Draft == null)
                throw new InvalidDataException("Invalid idea ownership or revision.");
            idea.Draft.Validate();
        }
        return (tasks, ideas);
    }

    private static void ValidateHistory(string path)
    {
        // Read after migration so boards predating Context have the same nullable column.
        using var input = Open(path, SqliteOpenMode.ReadOnly);
        using var query = input.CreateCommand();
        query.CommandText = "SELECT Id, Context FROM Entry WHERE Context IS NOT NULL";
        using var rows = query.ExecuteReader();
        while (rows.Read())
        {
            try
            {
                if (BoardContext.ReadEventContext(rows.GetString(1)) == null)
                    throw new System.Text.Json.JsonException("Missing event context.");
            }
            catch (System.Text.Json.JsonException error)
            {
                throw new InvalidDataException($"Invalid history context for entry {rows.GetInt64(0)}.", error);
            }
        }
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = mode, Pooling = false }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private const int TABLES = 3;
}
