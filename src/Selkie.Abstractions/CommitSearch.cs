namespace Selkie.Abstractions;

/// <summary>
/// Literal repository search in a single field, independent of the loaded graph.
/// </summary>
/// <param name="Field">
/// Commit metadata to match.
/// </param>
/// <param name="Text">
/// Text, hexadecimal prefix or ISO calendar date supplied by the user.
/// </param>
public sealed record CommitSearch(CommitField Field, string Text);
