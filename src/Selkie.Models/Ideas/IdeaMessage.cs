using System.Collections.Immutable;
using Selkie.Models.Board;

namespace Selkie.Models.Ideas;

/// <summary>
/// Records one participant's contribution, including references sent with a question.
/// </summary>
public sealed record IdeaMessage
{
    public required string Speaker { get; init; }
    public required string Text { get; init; }
    public DateTime At { get; init; } = DateTime.UtcNow;
    public ImmutableArray<TaskAttachment> Files { get; init; } = [];
}
