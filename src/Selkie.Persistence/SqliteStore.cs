using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Models.Ideas;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Uses a short-lived context for each transaction across UI and agent threads.
/// </summary>
public sealed class SqliteStore : IBoardStore, ILogRetention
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
        var created = db.Database.EnsureCreated();
        var version = db.Database.SqlQueryRaw<int>("SELECT user_version AS Value FROM pragma_user_version").ToArray().Single();
        if (version < 0 || version > SCHEMA_VERSION)
            throw new InvalidDataException($"Unsupported board schema {version}. Open it in a compatible Selkie.");
        if (version < SCHEMA_VERSION) UpgradeExistingBoard(db, version, created);
        db.Database.ExecuteSqlRaw(
            "CREATE INDEX IF NOT EXISTS IX_Selkie_AttemptSource ON Entry(WorkItemId, Attempt, Source, Id)");
    }

    private static void AddLegacyColumns(BoardContext db, List<string> updates)
    {
        const string projects = "SELECT name AS Value FROM pragma_table_info('Project')";
        const string tasks = "SELECT name AS Value FROM pragma_table_info('WorkItem')";
        var project = db.Database.SqlQueryRaw<string>(projects).ToHashSet();
        var workitem = db.Database.SqlQueryRaw<string>(tasks).ToHashSet();
        if (!project.Contains(nameof(Project.BranchPattern)))
        {
            var pattern = BranchTemplate.Default.Replace("{", "{{").Replace("}", "}}");
            updates.Add($"ALTER TABLE Project ADD COLUMN BranchPattern TEXT NOT NULL DEFAULT '{pattern}'");
        }
        if (!workitem.Contains(nameof(WorkItem.BranchName)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN BranchName TEXT");
        if (!project.Contains(nameof(Project.QueuePaused)))
            updates.Add("ALTER TABLE Project ADD COLUMN QueuePaused INTEGER NOT NULL DEFAULT 0");
        if (!project.Contains(nameof(Project.WaitForReview)))
            updates.Add("ALTER TABLE Project ADD COLUMN WaitForReview INTEGER NOT NULL DEFAULT 0");
        if (!project.Contains(nameof(Project.UseWorktrees)))
            updates.Add("ALTER TABLE Project ADD COLUMN UseWorktrees INTEGER NOT NULL DEFAULT 0");
        if (!project.Contains(nameof(Project.VerifyBuild)))
            updates.Add("ALTER TABLE Project ADD COLUMN VerifyBuild INTEGER NOT NULL DEFAULT 0");
        if (!project.Contains(nameof(Project.VerifyTests)))
            updates.Add("ALTER TABLE Project ADD COLUMN VerifyTests INTEGER NOT NULL DEFAULT 0");
        if (!project.Contains(nameof(Project.ReviewWithCodex)))
            updates.Add("ALTER TABLE Project ADD COLUMN ReviewWithCodex INTEGER NOT NULL DEFAULT 0");
        if (!workitem.Contains(nameof(WorkItem.FullAccess)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN FullAccess INTEGER NOT NULL DEFAULT 0");
        if (!workitem.Contains(nameof(WorkItem.FollowUp)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN FollowUp TEXT");
        if (!workitem.Contains(nameof(WorkItem.FollowUpFiles)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN FollowUpFiles TEXT NOT NULL DEFAULT '[]'");
        if (!workitem.Contains(nameof(WorkItem.Attachments)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN Attachments TEXT NOT NULL DEFAULT '[]'");
        if (!workitem.Contains(nameof(WorkItem.Isolated)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN Isolated INTEGER NOT NULL DEFAULT 0");
        if (!workitem.Contains(nameof(WorkItem.BaseRevision)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN BaseRevision TEXT");
        if (!workitem.Contains(nameof(WorkItem.Workflow)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN Workflow TEXT NULL");
        if (!workitem.Contains(nameof(WorkItem.Dependencies)))
            updates.Add("ALTER TABLE WorkItem ADD COLUMN Dependencies TEXT NOT NULL DEFAULT '[]'");
        const string events = "SELECT name AS Value FROM pragma_table_info('Entry')";
        if (!db.Database.SqlQueryRaw<string>(events).ToHashSet().Contains(nameof(Entry.Context)))
            updates.Add("ALTER TABLE Entry ADD COLUMN Context TEXT");
    }

    private static void UpgradeExistingBoard(BoardContext db, int version, bool created)
    {
        if (!created) BackupBeforeMigration(db);
        using var transaction = db.Database.BeginTransaction();
        if (version < BASELINE_VERSION)
        {
            var updates = new List<string>();
            AddLegacyColumns(db, updates);
            foreach (var statement in updates) db.Database.ExecuteSqlRaw(statement);
            db.Database.ExecuteSqlRaw("PRAGMA user_version = 1");
        }
        if (version < LOG_INDEX_VERSION)
        {
            db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_Selkie_History ON Entry(WorkItemId, Id)");
            db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_Selkie_Retention ON Entry(At)");
            db.Database.ExecuteSqlRaw("PRAGMA user_version = 2");
        }
        if (version < POLICY_VERSION)
        {
            const string columns = "SELECT name AS Value FROM pragma_table_info('Project')";
            if (!db.Database.SqlQueryRaw<string>(columns).Contains(nameof(Project.Policy)))
                db.Database.ExecuteSqlRaw("ALTER TABLE Project ADD COLUMN Policy TEXT NOT NULL DEFAULT '{{}}'");
            db.Database.ExecuteSqlRaw("PRAGMA user_version = 3");
        }
        if (version < ROADMAP_VERSION)
        {
            const string columns = "SELECT name AS Value FROM pragma_table_info('WorkItem')";
            if (!db.Database.SqlQueryRaw<string>(columns).Contains(nameof(WorkItem.Roadmap)))
                db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN Roadmap TEXT NOT NULL DEFAULT ''");
            db.Database.ExecuteSqlRaw("PRAGMA user_version = 4");
        }
        if (version < IDEA_VERSION)
        {
            if (!created)
            {
                db.Database.ExecuteSqlRaw("""
                    CREATE TABLE IF NOT EXISTS Idea (
                        Id TEXT NOT NULL PRIMARY KEY, ProjectId TEXT NOT NULL, Draft TEXT NOT NULL,
                        Revision INTEGER NOT NULL, Updated TEXT NOT NULL,
                        FOREIGN KEY(ProjectId) REFERENCES Project(Id) ON DELETE CASCADE
                    )
                    """);
                db.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_Idea_ProjectId_Updated " +
                    "ON Idea(ProjectId, Updated)");
            }
            db.Database.ExecuteSqlRaw("PRAGMA user_version = 5");
        }
        if (version < MEMORY_VERSION)
        {
            const string columns = "SELECT name AS Value FROM pragma_table_info('WorkItem')";
            if (!db.Database.SqlQueryRaw<string>(columns).Contains(nameof(WorkItem.SummaryOverride)))
                db.Database.ExecuteSqlRaw("ALTER TABLE WorkItem ADD COLUMN SummaryOverride TEXT");
            db.Database.ExecuteSqlRaw("PRAGMA user_version = 6");
        }
        if (version < SCHEMA_VERSION)
        {
            // Copy only accounting data. Neither task deletion nor log pruning erases a charge.
            db.Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS TokenCharge (
                    Id INTEGER PRIMARY KEY, WorkItemId TEXT NOT NULL, At TEXT NOT NULL, Context TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS IX_TokenCharge_At ON TokenCharge(At);
                INSERT OR IGNORE INTO TokenCharge (Id, WorkItemId, At, Context)
                    SELECT Id, WorkItemId, At, Context FROM Entry
                    WHERE Source = 'Usage' AND Context IS NOT NULL;
                CREATE TRIGGER IF NOT EXISTS RecordTokenCharge AFTER INSERT ON Entry
                    WHEN NEW.Source = 'Usage' AND NEW.Context IS NOT NULL
                    BEGIN
                        INSERT INTO TokenCharge (WorkItemId, At, Context)
                            VALUES (NEW.WorkItemId, NEW.At, NEW.Context);
                    END;
                PRAGMA user_version = 7;
                """);
        }
        transaction.Commit();
    }

    private static void BackupBeforeMigration(BoardContext db)
    {

        // SQLite's backup API includes committed WAL contents even when the main file is not checkpointed.
        db.Database.OpenConnection();
        var source = (SqliteConnection)db.Database.GetDbConnection();
        var backup = new SqliteConnectionStringBuilder
        {
            DataSource = $"{source.DataSource}.{DateTime.UtcNow:yyyyMMddHHmmssfff}.bak",
            Pooling = false
        };
        using (var destination = new SqliteConnection(backup.ToString()))
        {
            destination.Open();
            source.BackupDatabase(destination);
        }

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
    public IReadOnlyList<Entry> UsageSince(DateTime since)
    {
        using var db = new BoardContext(_settings);
        return Charges(db, since).ToList();
    }

    internal void ValidateCharges()
    {
        using var db = new BoardContext(_settings);
        const string trigger = """
            SELECT COUNT(*) AS Value FROM sqlite_schema
            WHERE type = 'trigger' AND name = 'RecordTokenCharge' AND tbl_name = 'Entry'
            """;
        if (db.Database.SqlQueryRaw<int>(trigger).Single() != 1)
            throw new InvalidDataException("Missing token accounting trigger.");
        // Stream the ledger with the same conversions as startup before replacing the live database.
        foreach (var charge in Charges(db, DateTime.MinValue))
            if (charge.Context == null || charge.Context.Delta < 0)
                throw new InvalidDataException("Invalid usage charge.");
    }

    private static IQueryable<Entry> Charges(BoardContext db, DateTime since) =>
        db.Set<Entry>().FromSql($"""
            SELECT Id, WorkItemId, At, Context, 0 AS Attempt, 'Usage' AS Source, '' AS Text
            FROM TokenCharge WHERE At >= {since}
            """).AsNoTracking();

    /// <inheritdoc/>
    public IReadOnlyList<EventContext> Checkpoints(WorkItemId id, int number)
    {
        using var db = new BoardContext(_settings);
        return db.Set<Entry>().AsNoTracking()
            .Where(e => e.WorkItemId == id && e.Attempt == number && e.Source == "Checkpoint")
            .OrderBy(e => e.Id).Select(e => e.Context).ToArray()
            .OfType<EventContext>().Where(c => c.CheckpointKey != null).ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Entry> History(WorkItemId id, long after = 0, int limit = int.MaxValue)
    {
        using var db = new BoardContext(_settings);
        return db.Set<Entry>().AsNoTracking().Where(e => e.WorkItemId == id && e.Id > after).OrderBy(e => e.Id)
            .Take(limit).ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Entry> ReportEvents(WorkItemId id, int attempt, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        using var db = new BoardContext(_settings);
        var events = db.Set<Entry>().AsNoTracking()
            .Where(e => e.WorkItemId == id && e.Attempt == attempt && (e.Source == "Tests" || e.Source == "Delivery"))
            .OrderByDescending(e => e.Id).Take(limit).ToArray();
        Array.Reverse(events);
        return events;
    }

    /// <inheritdoc/>
    public HistoryPage Page(WorkItemId id, long? cursor, bool forward)
    {
        using var db = new BoardContext(_settings);
        var all = db.Set<Entry>().AsNoTracking().Where(e => e.WorkItemId == id);
        var query = cursor == null ? all : forward ? all.Where(e => e.Id > cursor)
            : all.Where(e => e.Id < cursor);
        var ascending = forward && cursor.HasValue;
        var rows = (ascending ? query.OrderBy(e => e.Id) : query.OrderByDescending(e => e.Id))
            .Take(HistoryPage.SIZE).ToArray();
        if (!ascending) Array.Reverse(rows);
        if (rows.Length == 0) return new HistoryPage([], false, false);
        var first = rows[0].Id;
        var last = rows[^1].Id;
        var latest = all.OrderByDescending(e => e.Id).Select(e => e.Attempt).FirstOrDefault();
        var events = all.Where(e => e.Attempt == latest && e.Source == "Workflow" && e.Context != null)
            .OrderBy(e => e.Id).Select(e => e.Context).ToArray();
        // A concurrent append during the latest read must not pause automatic following.
        var newer = cursor.HasValue && all.Any(e => e.Id > last);
        return new HistoryPage(rows, all.Any(e => e.Id < first), newer)
        {
            NodeStates = events.OfType<EventContext>().Where(c => c.NodeId.HasValue && c.NodeStatus != null)
                .GroupBy(c => c.NodeId!.Value).ToDictionary(g => g.Key, g => g.Last().NodeStatus!)
        };
    }

    /// <summary>
    /// Prunes verbose tool traces and streamed fragments of accepted tasks, retaining messages and audit events.
    /// </summary>
    /// <param name="before">
    /// Exclusive UTC retention cutoff.
    /// </param>
    public int Prune(DateTime before)
    {
        if (before.Kind != DateTimeKind.Utc || before > DateTime.UtcNow)
            throw new ArgumentException("Supply a past UTC retention cutoff.");
        using var db = new BoardContext(_settings);
        var done = db.Set<WorkItem>().Where(t => t.Stage == Stage.Done).Select(t => t.Id);
        return db.Set<Entry>().Where(e => e.At < before && done.Contains(e.WorkItemId) &&
            (e.Source == "Text" || e.Source == "Output" || e.Source == "Command" || e.Source == "Verification"))
            .ExecuteDelete();
    }

    internal IReadOnlyList<Idea> AllIdeas()
    {
        using var db = new BoardContext(_settings);
        return db.Set<Idea>().AsNoTracking().ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Idea> Ideas(ProjectId project)
    {
        using var db = new BoardContext(_settings);
        return db.Set<Idea>().AsNoTracking().Where(i => i.ProjectId == project)
            .OrderByDescending(i => i.Updated).ToArray();
    }

    /// <inheritdoc/>
    public void SaveIdea(Idea idea, IReadOnlyList<WorkItem> cards, Project? queue)
    {
        using var db = new BoardContext(_settings);
        if (idea.Revision == 1) db.Add(idea);
        else
        {
            var entry = db.Entry(idea);
            entry.State = EntityState.Modified;
            entry.Property(i => i.Revision).OriginalValue = idea.Revision - 1;
        }
        if (queue != null) db.Entry(queue).State = EntityState.Modified;
        db.AddRange(cards);
        try { db.SaveChanges(); }
        catch (DbUpdateConcurrencyException error)
        {
            throw new InvalidOperationException("This idea has changed. Reopen it before saving.", error);
        }
    }

    /// <inheritdoc/>
    public void SaveMemory(Project project, IReadOnlyCollection<WorkItem> tasks)
    {
        using var db = new BoardContext(_settings);
        db.Entry(project).Property(p => p.Policy).IsModified = true;
        foreach (var task in tasks)
        {
            if (task.ProjectId != project.Id || task.Stage != Stage.Done)
                throw new InvalidOperationException("Only accepted tasks from this project can be annotated.");
            db.Entry(task).Property(t => t.SummaryOverride).IsModified = true;
        }
        db.SaveChanges();
    }

    /// <inheritdoc/>
    public void Register(Project project, Idea? idea, IReadOnlyList<WorkItem>? cards = null)
    {
        using var db = new BoardContext(_settings);
        db.Add(project);
        if (cards != null) db.AddRange(cards);
        if (idea != null) db.Add(idea);
        db.SaveChanges();
    }

    /// <inheritdoc/>
    public void SaveUsage(Project project, Entry entry)
    {
        using var db = new BoardContext(_settings);
        db.Entry(project).Property(p => p.Policy).IsModified = true;
        db.Add(entry);
        db.SaveChanges();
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
        foreach (var batch in items.Chunk(LOOKUP_BATCH))
        {
            var ids = batch.Select(item => item.Id).ToArray();
            var existing = db.Set<WorkItem>().Where(item => ids.Contains(item.Id)).Select(item => item.Id).ToHashSet();
            foreach (var task in batch)
                db.Entry(task).State = existing.Contains(task.Id) ? EntityState.Modified : EntityState.Added;
        }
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
        db.Database.OpenConnection();
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        connection.CreateFunction<string, string, bool>("selkie_contains",
            (value, phrase) => value.Contains(phrase, StringComparison.OrdinalIgnoreCase), isDeterministic: true);
        return db.Database.SqlQuery<Guid>($"""
            SELECT w.Id AS Value FROM WorkItem w
            WHERE EXISTS (SELECT 1 FROM Entry e WHERE e.WorkItemId = w.Id AND selkie_contains(e.Text, {text}))
            """).AsEnumerable().Select(id => new WorkItemId(id)).ToHashSet();
    }

    private const int LOOKUP_BATCH = 512;
    private const int BASELINE_VERSION = 1;
    private const int LOG_INDEX_VERSION = 2;
    private const int POLICY_VERSION = 3;
    private const int ROADMAP_VERSION = 4;
    private const int IDEA_VERSION = 5;
    private const int MEMORY_VERSION = 6;
    internal const int SCHEMA_VERSION = 7;
    private readonly DbContextOptions<BoardContext> _settings;
}
