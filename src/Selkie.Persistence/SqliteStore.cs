using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Uses a short-lived context for each transaction across UI and agent threads.
/// </summary>
public sealed class SqliteStore : IBoardStore
{
    /// <summary>
    /// Creates the local database on first use.
    /// </summary>
    /// <param name="options">
    /// Absolute database path.
    /// </param>
    public SqliteStore(IOptions<StorageOptions> options)
    {
        var path = options.Value.FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var connection = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false };
        _settings = new DbContextOptionsBuilder<BoardContext>().UseSqlite(connection.ToString()).Options;
        using var db = new BoardContext(_settings);
        if (!db.Database.EnsureCreated()) UpgradeExistingBoard(db);
    }

    private static void UpgradeExistingBoard(BoardContext db)
    {
        // Pre-0.3 databases were created without EF migration metadata.
        using var transaction = db.Database.BeginTransaction();
        const string inspect = "SELECT COUNT(*) AS Value FROM pragma_table_info('WorkItem') WHERE name = 'FullAccess'";
        if (db.Database.SqlQueryRaw<int>(inspect).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN FullAccess INTEGER NOT NULL DEFAULT 0");
        const string followUp = "SELECT COUNT(*) AS Value FROM pragma_table_info('WorkItem') WHERE name = 'FollowUp'";
        if (db.Database.SqlQueryRaw<int>(followUp).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN FollowUp TEXT");
        const string paused = "SELECT COUNT(*) AS Value FROM pragma_table_info('Project') WHERE name = 'QueuePaused'";
        if (db.Database.SqlQueryRaw<int>(paused).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE Project ADD COLUMN QueuePaused INTEGER NOT NULL DEFAULT 0");
        const string review = "SELECT COUNT(*) AS Value FROM pragma_table_info('Project') WHERE name = 'WaitForReview'";
        if (db.Database.SqlQueryRaw<int>(review).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE Project ADD COLUMN WaitForReview INTEGER NOT NULL DEFAULT 0");
        const string inputs = "SELECT COUNT(*) AS Value FROM pragma_table_info('WorkItem') WHERE name = 'Attachments'";
        if (db.Database.SqlQueryRaw<int>(inputs).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN Attachments TEXT NOT NULL DEFAULT '[]'");
        const string trees = "SELECT COUNT(*) AS Value FROM pragma_table_info('Project') WHERE name = 'UseWorktrees'";
        if (db.Database.SqlQueryRaw<int>(trees).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE Project ADD COLUMN UseWorktrees INTEGER NOT NULL DEFAULT 0");
        const string tree = "SELECT COUNT(*) AS Value FROM pragma_table_info('WorkItem') WHERE name = 'Isolated'";
        if (db.Database.SqlQueryRaw<int>(tree).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN Isolated INTEGER NOT NULL DEFAULT 0");
        const string revision =
            "SELECT COUNT(*) AS Value FROM pragma_table_info('WorkItem') WHERE name = 'BaseRevision'";
        if (db.Database.SqlQueryRaw<int>(revision).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN BaseRevision TEXT");
        const string dependencies =
            "SELECT COUNT(*) AS Value FROM pragma_table_info('WorkItem') WHERE name = 'Dependencies'";
        if (db.Database.SqlQueryRaw<int>(dependencies).Single() == 0)
            db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN Dependencies TEXT NOT NULL DEFAULT '[]'");
        const string flags = "SELECT name AS Value FROM pragma_table_info('Project')";
        var columns = db.Database.SqlQueryRaw<string>(flags).ToHashSet();
        if (!columns.Contains(nameof(Project.VerifyBuild)))
            db.Database.ExecuteSqlRaw("ALTER TABLE Project ADD COLUMN VerifyBuild INTEGER NOT NULL DEFAULT 0");
        if (!columns.Contains(nameof(Project.VerifyTests)))
            db.Database.ExecuteSqlRaw("ALTER TABLE Project ADD COLUMN VerifyTests INTEGER NOT NULL DEFAULT 0");
        if (!columns.Contains(nameof(Project.ReviewWithCodex)))
            db.Database.ExecuteSqlRaw("ALTER TABLE Project ADD COLUMN ReviewWithCodex INTEGER NOT NULL DEFAULT 0");
        transaction.Commit();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Project> Projects()
    {
        using var db = new BoardContext(_settings);
        return db.Set<Project>().OrderBy(p => p.Name).ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<WorkItem> Tasks()
    {
        using var db = new BoardContext(_settings);
        return db.Set<WorkItem>().ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Entry> History(WorkItemId id, long after = 0)
    {
        using var db = new BoardContext(_settings);
        return db.Set<Entry>().Where(e => e.WorkItemId == id && e.Id > after).OrderBy(e => e.Id).ToArray();
    }

    /// <inheritdoc/>
    public void Save(Project project)
    {
        using var db = new BoardContext(_settings);
        db.Entry(project).State = db.Set<Project>().Any(p => p.Id == project.Id)
            ? EntityState.Modified : EntityState.Added;
        db.SaveChanges();
    }

    /// <inheritdoc/>
    public void Save(IReadOnlyCollection<WorkItem> items, Entry? entry = null)
    {
        using var db = new BoardContext(_settings);
        foreach (var task in items)
            db.Entry(task).State = db.Set<WorkItem>().Any(t => t.Id == task.Id)
                ? EntityState.Modified : EntityState.Added;
        if (entry != null) db.Add(entry);
        db.SaveChanges();
    }

    /// <inheritdoc/>
    public void Delete(WorkItem item)
    {
        using var db = new BoardContext(_settings);
        db.Remove(item);
        db.SaveChanges();
    }

    /// <inheritdoc/>
    public IReadOnlySet<WorkItemId> SearchHistory(string text)
    {
        using var db = new BoardContext(_settings);
        var phrase = text.ToLowerInvariant();
        return db.Set<Entry>().Where(e => e.Text.ToLower().Contains(phrase))
            .Select(e => e.WorkItemId).Distinct().ToHashSet();
    }

    private readonly DbContextOptions<BoardContext> _settings;
}
