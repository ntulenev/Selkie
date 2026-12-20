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
        builder.Entity<Project>().HasIndex(p => p.Path).IsUnique();
        builder.Entity<WorkItem>().HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId);
        builder.Entity<Entry>().HasOne<WorkItem>().WithMany().HasForeignKey(e => e.WorkItemId);
    }
}
