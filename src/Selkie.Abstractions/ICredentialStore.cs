namespace Selkie.Abstractions;

/// <summary>
/// Local provider secrets kept outside project data and exported workspaces.
/// </summary>
public interface ICredentialStore
{
    /// <summary>
    /// Looks up a provider token for this Windows user.
    /// </summary>
    /// <param name="key">
    /// Local connection identifier.
    /// </param>
    string? Read(Guid key);

    /// <summary>
    /// Stores or replaces a token.
    /// </summary>
    /// <param name="key">
    /// Local connection identifier.
    /// </param>
    /// <param name="secret">
    /// Value to protect.
    /// </param>
    void Store(Guid key, string secret);

    /// <summary>
    /// Removes the token if present.
    /// </summary>
    /// <param name="key">
    /// Local connection identifier.
    /// </param>
    void Forget(Guid key);
}
