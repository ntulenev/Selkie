using System.Collections.Immutable;
using Selkie.Models.Board;

namespace Selkie.Presentation;

/// <summary>
/// Unsent feedback from one reviewed attempt. Files remain owned until submission or discard.
/// </summary>
/// <param name="Attempt">
/// Attempt the author was reviewing when the draft was written.
/// </param>
/// <param name="Text">
/// Requested changes, including unfinished text.
/// </param>
/// <param name="Files">
/// Clipboard images attached to this draft.
/// </param>
public sealed record ReviewDraft(int Attempt, string Text, ImmutableArray<TaskAttachment> Files);
