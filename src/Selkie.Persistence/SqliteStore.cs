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
        db.Database.EnsureCreated();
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

    private readonly DbContextOptions<BoardContext> _settings;
}
