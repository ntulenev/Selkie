using System.Collections.Immutable;
using Selkie.Models.Board;
using Selkie.Models.Workflows;

namespace Selkie.Models.Ideas;

/// <summary>
/// Stores a discussion, unsent input and an optional editable proposal for one repository.
/// </summary>
public sealed record IdeaDraft
{
    /// <summary>
    /// Checks the planning boundary independently of desktop controls.
    /// </summary>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        ArgumentNullException.ThrowIfNull(Input);
        ArgumentNullException.ThrowIfNull(Architect);
        if (Messages.IsDefault || Files.IsDefault || Proposal.IsDefault || TaskIds.IsDefault ||
            Messages.Any(m => m == null || string.IsNullOrWhiteSpace(m.Speaker) || m.Text == null ||
                m.Files.IsDefault || m.Files.Any(file => file == null)) ||
            TaskIds.Any(id => id == null) || Files.Any(file => file == null) ||
            Proposal.Any(row => row == null || row.Title == null || row.Description == null ||
                row.Criteria == null || row.Prerequisites == null || row.Model == null || row.Effort == null ||
                row.Instructions == null || !Enum.IsDefined(row.Priority)))
            throw new ArgumentException("Invalid idea history or proposal.");
        foreach (var row in Proposal) row.Workflow?.Validate();
        Architect.Validate();
        if (Architect.Access != ProfileAccess.ReadOnly)
            throw new ArgumentException("Ideas require a read-only architect.");
        if (Proposal.Length > MAX_TASKS)
            throw new ArgumentException($"Limit each proposal to {MAX_TASKS} tasks.");
        if (Files.Length > TaskAttachment.MAX_COUNT ||
            Files.DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Count() != Files.Length)
            throw new ArgumentException("Choose up to five distinct attachments.");
    }

    public required AgentProfile Architect { get; init; }
    public string Title { get; init; } = "New idea";
    public string Input { get; init; } = "";
    public ImmutableArray<TaskAttachment> Files { get; init; } = [];
    public ImmutableArray<IdeaMessage> Messages { get; init; } = [];
    public ImmutableArray<IdeaTask> Proposal { get; init; } = [];
    public ImmutableArray<WorkItemId> TaskIds { get; init; } = [];
    public string? ThreadId { get; init; }
    public const int MAX_TASKS = 50;
}
