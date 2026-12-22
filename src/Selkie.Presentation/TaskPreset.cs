using Selkie.Models.Board;
using Selkie.Models.Workflows;

namespace Selkie.Presentation;

/// <summary>
/// Reusable task text and execution choices, without identity, permission grants or thread state.
/// </summary>
/// <param name="Title">
/// Short summary.
/// </param>
/// <param name="Description">
/// Task goal.
/// </param>
/// <param name="Instructions">
/// Task-specific constraints.
/// </param>
/// <param name="Priority">
/// Queue band.
/// </param>
/// <param name="Model">
/// Optional model override.
/// </param>
/// <param name="Effort">
/// Optional reasoning override.
/// </param>
/// <param name="Files">
/// References saved for draft recovery only.
/// </param>
/// <param name="Dependencies">
/// Project-specific links for draft recovery.
/// </param>
/// <param name="Workflow">
/// Optional snapshot of the selected agent roles and budgets.
/// </param>
public sealed record TaskPreset(string Title, string Description, string Instructions, Priority Priority,
    string Model, string Effort, TaskAttachment[] Files, WorkItemId[]? Dependencies = null, Workflow? Workflow = null)
{
    /// <summary>
    /// Records a pending revocation of an existing task grant. A draft can never grant access.
    /// </summary>
    public bool RevokeFullAccess { get; init; }

    /// <summary>
    /// Identifies the editable task values when editing began. Older drafts have no baseline.
    /// </summary>
    public string? OriginalVersion { get; init; }
}
