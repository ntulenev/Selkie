namespace Selkie.Abstractions;

/// <summary>
/// Explicit operator actions available in the isolated checkout review.
/// </summary>
public enum GitAction
{
    Inspect, Commit, Merge, Push, CommitSelected, CheckMerge, Cleanup, CreatePull, PullStatus, MergeAndAccept, RestoreSelected
}
