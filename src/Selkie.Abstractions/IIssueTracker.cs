namespace Selkie.Abstractions;

/// <summary>
/// Resolves a single remote issue into a draft without creating or scheduling a local task.
/// </summary>
public interface IIssueTracker
{
    /// <summary>
    /// Reads the title, description and canonical source link.
    /// </summary>
    /// <param name="key">
    /// Provider-specific issue identifier.
    /// </param>
    /// <param name="token">
    /// User cancellation.
    /// </param>
    Task<(string Title, string Description, Uri Link)> ReadAsync(string key, CancellationToken token);
}
