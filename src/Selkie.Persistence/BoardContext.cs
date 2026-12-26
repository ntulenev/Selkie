using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Selkie.Models.Ideas;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;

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
        var ideas = builder.Entity<Idea>();
        ideas.Property(i => i.Id).HasConversion(id => id.Value, id => new IdeaId(id)).ValueGeneratedNever();
        ideas.Property(i => i.ProjectId).HasConversion(id => id.Value, id => new ProjectId(id))
            .IsConcurrencyToken();
        ideas.Property(i => i.Revision).IsConcurrencyToken();
        ideas.Property(i => i.Draft).HasConversion(
            draft => JsonSerializer.Serialize(draft, _keys),
            json => JsonSerializer.Deserialize<IdeaDraft>(json, _keys) ?? MissingDraft());
        ideas.HasOne<Project>().WithMany().HasForeignKey(i => i.ProjectId);
        ideas.HasIndex(i => new { i.ProjectId, i.Updated });
        // Value converters retain the original SQLite TEXT keys and paths.
        builder.Entity<Project>().Property(p => p.Id)
            .HasConversion(id => id.Value, value => new ProjectId(value)).ValueGeneratedNever();
        builder.Entity<Project>().Property(p => p.Policy).HasConversion(
            policy => JsonSerializer.Serialize(policy, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<ExecutionPolicy>(json, JsonSerializerOptions.Default)
                ?? MissingPolicy());
        builder.Entity<Project>().Property(p => p.Path)
            .HasConversion(path => path.Value, value => new RepositoryPath(value));
        builder.Entity<WorkItem>().Property(t => t.Workflow).HasConversion(
            value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<Workflow>(json, JsonSerializerOptions.Default)
                ?? MissingWorkflow());
        builder.Entity<WorkItem>().Property(t => t.Dependencies).HasConversion(
            ids => JsonSerializer.Serialize(ids, _keys),
            json => JsonSerializer.Deserialize<ImmutableArray<WorkItemId>>(json, _keys));
        builder.Entity<WorkItem>().Property(t => t.FollowUpFiles).HasConversion(
            files => JsonSerializer.Serialize(files, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<ImmutableArray<TaskAttachment>>(json, JsonSerializerOptions.Default));
        builder.Entity<WorkItem>().Property(t => t.Attachments).HasConversion(
            files => JsonSerializer.Serialize(files, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<ImmutableArray<TaskAttachment>>(json, JsonSerializerOptions.Default));
        builder.Entity<WorkItem>().Property(t => t.FullAccess).HasDefaultValue(false);
        builder.Entity<WorkItem>().Property(t => t.Id)
            .HasConversion(id => id.Value, value => new WorkItemId(value)).ValueGeneratedNever();
        builder.Entity<WorkItem>().Property(t => t.ProjectId)
            .HasConversion(id => id.Value, value => new ProjectId(value));
        builder.Entity<Entry>().Property(e => e.Context).HasConversion(
            value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default),
            json => ReadEventContext(json));
        builder.Entity<Entry>().Property(e => e.WorkItemId)
            .HasConversion(id => id.Value, value => new WorkItemId(value));
        builder.Entity<Project>().HasIndex(p => p.Path).IsUnique();
        builder.Entity<WorkItem>().HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId);
        builder.Entity<Entry>().HasOne<WorkItem>().WithMany().HasForeignKey(e => e.WorkItemId);
    }
    internal static EventContext? ReadEventContext(string json) =>
        JsonSerializer.Deserialize<EventContext>(json, JsonSerializerOptions.Default);

    private static IdeaDraft MissingDraft() => throw new JsonException("Invalid idea draft.");
    private static ExecutionPolicy MissingPolicy() => throw new JsonException("Invalid project policy.");
    private static Workflow MissingWorkflow() => throw new JsonException("Invalid stored workflow.");

    private static readonly JsonSerializerOptions _keys = StoredIdentifiers.Options();
}
