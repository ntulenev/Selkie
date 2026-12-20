using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>Location of the local board database.</summary>
public sealed class StorageOptions
{
    public string FilePath { get; set; } = "";
}

/// <summary>Uses a short-lived context for each transaction across UI and agent threads.</summary>
public sealed class SqliteStore : IBoardStore
{
    /// <summary>Creates the local database on first use.</summary>
    /// <param name="options">Absolute database path.</param>
    public SqliteStore(IOptions<StorageOptions> options)
    {
        var path = options.Value.FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var connection = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false };
        settings = new DbContextOptionsBuilder<BoardContext>().UseSqlite(connection.ToString()).Options;
        using var db = new BoardContext(settings);
        db.Database.EnsureCreated();
    }

    /// <inheritdoc/>
    public Project[] Projects()
    {
        using var db = new BoardContext(settings);
        return db.Set<Project>().OrderBy(p => p.Name).ToArray();
    }

    /// <inheritdoc/>
    public WorkItem[] Tasks()
    {
        using var db = new BoardContext(settings);
        return db.Set<WorkItem>().ToArray();
    }

    /// <inheritdoc/>
    public Entry[] History(Guid id)
    {
        using var db = new BoardContext(settings);
        return db.Set<Entry>().Where(e => e.WorkItemId == id).OrderBy(e => e.Id).ToArray();
    }

    /// <inheritdoc/>
    public void Save(Project project)
    {
        using var db = new BoardContext(settings);
        db.Entry(project).State = db.Set<Project>().Any(p => p.Id == project.Id)
            ? EntityState.Modified : EntityState.Added;
        db.SaveChanges();
    }

    /// <inheritdoc/>
    public void Save(WorkItem[] items, Entry? entry = null)
    {
        using var db = new BoardContext(settings);
        foreach (var task in items)
            db.Entry(task).State = db.Set<WorkItem>().Any(t => t.Id == task.Id)
                ? EntityState.Modified : EntityState.Added;
        if (entry != null) db.Add(entry);
        db.SaveChanges();
    }

    /// <inheritdoc/>
    public void Delete(WorkItem item)
    {
        using var db = new BoardContext(settings);
        db.Remove(item);
        db.SaveChanges();
    }

    /// <summary>Maps project ownership and cascading task history.</summary>
    /// <param name="options">SQLite provider configuration.</param>
    private sealed class BoardContext(DbContextOptions<BoardContext> options) : DbContext(options)
    {
        /// <inheritdoc/>
        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.Entity<Project>().HasIndex(p => p.Path).IsUnique();
            builder.Entity<WorkItem>().HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId);
            builder.Entity<Entry>().HasOne<WorkItem>().WithMany().HasForeignKey(e => e.WorkItemId);
        }
    }

    private readonly DbContextOptions<BoardContext> settings;
}

