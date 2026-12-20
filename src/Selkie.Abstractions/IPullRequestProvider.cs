namespace Selkie.Abstractions;

/// <summary>
/// Identifies a supported remote and retrieves or creates a draft for a verified branch.
/// </summary>
public interface IPullRequestProvider
{
    /// <summary>
    /// Recognizes an origin without contacting the remote.
    /// </summary>
    /// <param name="remote">
    /// Git origin URL.
    /// </param>
    string? Identify(string remote);

    /// <summary>
    /// Reads status, optionally creating a missing draft.
    /// </summary>
    /// <param name="review">
    /// Reviewed checkout snapshot.
    /// </param>
    /// <param name="title">
    /// Draft title, or null for status only.
    /// </param>
    /// <param name="run">
    /// Cancellable command runner scoped to the checkout.
    /// </param>
    Task<GitReview> QueryAsync(GitReview review, string? title, Func<string[], Task<string>> run);
}
