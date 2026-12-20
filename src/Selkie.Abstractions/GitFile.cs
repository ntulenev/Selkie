namespace Selkie.Abstractions;

/// <summary>
/// A literal path and its unified diff in either the pending or committed portion of a review.
/// </summary>
/// <param name="Path">
/// Relative Git path, never a pathspec expression.
/// </param>
/// <param name="Status">
/// Change type reported by Git.
/// </param>
/// <param name="Patch">
/// Unified patch with full object IDs for stale review detection.
/// </param>
/// <param name="Pending">
/// Whether this file may be included in the next commit.
/// </param>
public sealed record GitFile(string Path, string Status, string Patch, bool Pending);
