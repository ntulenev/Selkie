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

    /// <summary>
    /// Resolves one new Windows folder directly below an absolute parent.
    /// </summary>
    /// <param name="parent">
    /// Folder containing the new repository.
    /// </param>
    /// <param name="name">
    /// Single project directory name.
    /// </param>
    public static RepositoryPath NewChild(string parent, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var root = new RepositoryPath(parent);
        var leaf = name.Trim();
        if (leaf.EndsWith('.') || leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            leaf.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
            System.Text.RegularExpressions.Regex.IsMatch(leaf.Split('.')[0].TrimEnd(),
                @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new ArgumentException("Choose a valid project folder name without path separators.");
        return new RepositoryPath(Path.Combine(root.Value, leaf));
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
