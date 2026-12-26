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
    string Diff)
{
    /// <summary>
    /// Compares the exact reviewed state independently of the operator's selection.
    /// </summary>
    /// <param name="previous">
    /// Snapshot presented for confirmation.
    /// </param>
    public bool Matches(GitReview? previous) => previous != null &&
        Directory == previous.Directory && Branch == previous.Branch && Target == previous.Target &&
        Commit == previous.Commit && TargetCommit == previous.TargetCommit && Diff == previous.Diff &&
        Repository == previous.Repository && Files.SequenceEqual(previous.Files);

    public string? Repository { get; init; }
    public string PullStatus { get; init; } = "";
    public string? PullUrl { get; init; }
    public bool GitHub => Repository != null;
    public bool CanCleanup { get; init; }
    public bool TargetDirty { get; init; }
    public bool Removed { get; init; }
    public string Conflicts { get; init; } = "";
    public bool HasConflicts => Conflicts.Length > 0;
    public IReadOnlyList<GitFile> Files { get; init; } = [];
    public IReadOnlyList<string> SelectedPaths { get; init; } = [];
}
