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
    public static void Validate(string path)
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
        var projects = store.Projects();
        foreach (var project in projects) project.ValidateScheduling();
        foreach (var task in store.Tasks())
        {
            if (!projects.Any(p => p.Id == task.ProjectId)) throw new InvalidDataException("Missing project.");
            task.Workflow?.Validate();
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
