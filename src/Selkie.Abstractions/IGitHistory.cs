using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Read-only access to the project graph and the selected changes.
/// </summary>
public interface IGitHistory
{
    /// <summary>
    /// Reads the current branch and a bounded preview of pending changes.
    /// </summary>
    /// <param name="path">
    /// Registered checkout root.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<GitStatus> StatusAsync(RepositoryPath path, CancellationToken token);

    /// <summary>
    /// Loads reachable commits with one extra row to detect older history.
    /// </summary>
    /// <param name="path">
    /// Registered checkout root.
    /// </param>
    /// <param name="current">
    /// Restrict to the current branch.
    /// </param>
    /// <param name="skip">
    /// Number of commits to skip.
    /// </param>
    /// <param name="limit">
    /// Requested row count.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    /// <param name="search">
    /// Optional repository search applied before paging.
    /// </param>
    Task<GitTimeline> TimelineAsync(RepositoryPath path, bool current, int skip, int limit, CancellationToken token,
        CommitSearch? search = null);

    /// <summary>
    /// Lists changes compared with the first parent or the empty tree.
    /// </summary>
    /// <param name="path">
    /// Registered checkout root.
    /// </param>
    /// <param name="commit">
    /// Selected history entry.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    /// <param name="offset">
    /// Number of complete change records preceding this page.
    /// </param>
    /// <param name="filter">
    /// Literal substring of either side of a rename.
    /// </param>
    /// <param name="directory">
    /// Exact parent folder of the destination path, empty for root or null for all folders.
    /// </param>
    Task<GitChangePage> FilesAsync(RepositoryPath path, GitCommit commit, CancellationToken token, int offset = 0,
        string filter = "", string? directory = null);

    /// <summary>
    /// Loads one unified patch with external diff drivers disabled.
    /// </summary>
    /// <param name="path">
    /// Registered checkout root.
    /// </param>
    /// <param name="commit">
    /// Selected history entry.
    /// </param>
    /// <param name="file">
    /// File selected from the commit.
    /// </param>
    /// <param name="token">
    /// Cancellation request.
    /// </param>
    Task<GitPatch> PatchAsync(RepositoryPath path, GitCommit commit, GitChange file, CancellationToken token);
}
