using Selkie.Models.Board;
using Selkie.Models.Ideas;

namespace Selkie.Presentation;

/// <summary>
/// Enumerates every persisted reference before collecting or exporting clipboard images.
/// </summary>
public static class AttachmentReferences
{
    /// <summary>
    /// Includes both unsent idea drafts and earlier discussion turns.
    /// </summary>
    /// <param name="ideas">
    /// Persisted project discussions.
    /// </param>
    public static IEnumerable<TaskAttachment> IdeaFiles(IEnumerable<Idea> ideas) =>
        ideas.SelectMany(idea => idea.Draft.Files.Concat(idea.Draft.Messages.SelectMany(message => message.Files)));

    /// <summary>
    /// Enumerates all attachment references from one captured workspace and board.
    /// </summary>
    /// <param name="workspace">
    /// Saved editor state.
    /// </param>
    /// <param name="items">
    /// Board tasks including follow-ups.
    /// </param>
    /// <param name="ideas">
    /// Saved ideas and messages.
    /// </param>
    public static IEnumerable<TaskAttachment> All(WorkspaceData workspace, IEnumerable<WorkItem> items, IEnumerable<Idea> ideas) =>
        items.SelectMany(item => item.Attachments.Concat(item.FollowUpFiles))
            .Concat(workspace.Drafts.Values.Concat(workspace.Templates.Values).SelectMany(draft => draft.Files))
            .Concat(workspace.ReviewDrafts.Values.SelectMany(draft => draft.Files))
            .Concat(IdeaFiles(ideas));

    /// <summary>
    /// Returns distinct file paths from one captured workspace and board.
    /// </summary>
    /// <param name="workspace">
    /// Saved editor state.
    /// </param>
    /// <param name="items">
    /// Board tasks including follow-ups.
    /// </param>
    /// <param name="ideas">
    /// Saved ideas and messages.
    /// </param>
    public static HashSet<string> Paths(WorkspaceData workspace, IEnumerable<WorkItem> items, IEnumerable<Idea> ideas) =>
        All(workspace, items, ideas).Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
