namespace Selkie.Models.Projects;

/// <summary>
/// Normalized absolute working directory using Windows path comparison.
/// </summary>
public sealed record RepositoryPath
{
    /// <summary>
    /// Normalizes an absolute checkout path without accessing the filesystem.
    /// </summary>
    /// <param name="value">
    /// Candidate repository root.
    /// </param>
    public RepositoryPath(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        value = value.Trim();
        if (!Path.IsPathFullyQualified(value))
            throw new ArgumentException("Select an absolute repository path.", nameof(value));
        Value = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
    }

    /// <inheritdoc/>
    public bool Equals(RepositoryPath? other) => _comparer.Equals(Value, other?.Value);

    /// <inheritdoc/>
    public override int GetHashCode() => _comparer.GetHashCode(Value);

    /// <inheritdoc/>
    public override string ToString() => Value;

    public string Value { get; }

    private static readonly StringComparer _comparer = StringComparer.OrdinalIgnoreCase;
}
