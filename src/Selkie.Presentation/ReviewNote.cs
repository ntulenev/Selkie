using Selkie.Models.Board;

namespace Selkie.Presentation;

/// <summary>
/// A local line comment anchored to the file, revision and text the reviewer saw.
/// </summary>
/// <param name="TaskId">
/// Owning task.
/// </param>
/// <param name="Path">
/// Relative Git file name.
/// </param>
/// <param name="Revision">
/// Reviewed head revision.
/// </param>
/// <param name="Side">
/// Before or after pane.
/// </param>
/// <param name="Line">
/// One-based source coordinate.
/// </param>
/// <param name="Source">
/// Line text at review time.
/// </param>
/// <param name="Comment">
/// Feedback entered by the reviewer.
/// </param>
public sealed record ReviewNote(WorkItemId TaskId, string Path, string Revision, string Side, int Line,
    string Source, string Comment)
{
    internal bool IsValid => TaskId != null && !string.IsNullOrWhiteSpace(Path) &&
        !string.IsNullOrWhiteSpace(Revision) && Side is "Before" or "After" && Line > 0 &&
        Source != null && !string.IsNullOrWhiteSpace(Comment);

    public string Label => $"{Path}:{Line} ({Side})  ·  {Comment}";
    public string Feedback => $"{Path}:{Line} ({Side}, {Revision})\n> {Source}\n{Comment}";
}
