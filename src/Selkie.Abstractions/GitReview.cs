namespace Selkie.Abstractions;

/// <summary>
/// Review snapshot with explicit source and destination for an operator decision.
/// </summary>
/// <param name="Directory">
/// Checkout containing the files.
/// </param>
/// <param name="Branch">
/// Checked out task branch.
/// </param>
/// <param name="Target">
/// Current project branch.
/// </param>
/// <param name="Commit">
/// Checked out task revision.
/// </param>
/// <param name="TargetCommit">
/// Project revision at inspection time.
/// </param>
/// <param name="Diff">
/// Status and unified patch.
/// </param>
public sealed record GitReview(string Directory, string Branch, string Target, string Commit, string TargetCommit,
    string Diff);
