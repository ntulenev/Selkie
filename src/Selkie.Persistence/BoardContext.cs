using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Maps project ownership and cascading task history.
/// </summary>
/// <param name="options">
/// SQLite provider configuration.
/// </param>
internal sealed class BoardContext(DbContextOptions<BoardContext> options) : DbContext(options)
{
    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Value converters retain the original SQLite TEXT keys and paths.
        builder.Entity<Project>().Property(p => p.Id)
            .HasConversion(id => id.Value, value => new ProjectId(value)).ValueGeneratedNever();
        builder.Entity<Project>().Property(p => p.Path)
            .HasConversion(path => path.Value, value => new RepositoryPath(value));
        builder.Entity<WorkItem>().Property(t => t.Id)
            .HasConversion(id => id.Value, value => new WorkItemId(value)).ValueGeneratedNever();
        builder.Entity<WorkItem>().Property(t => t.ProjectId)
            .HasConversion(id => id.Value, value => new ProjectId(value));
        builder.Entity<Entry>().Property(e => e.WorkItemId)
            .HasConversion(id => id.Value, value => new WorkItemId(value));
        builder.Entity<Project>().HasIndex(p => p.Path).IsUnique();
        builder.Entity<WorkItem>().HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId);
        builder.Entity<Entry>().HasOne<WorkItem>().WithMany().HasForeignKey(e => e.WorkItemId);
    }
}
