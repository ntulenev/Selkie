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
public sealed record GitFile(string Path, string Status, string Patch, bool Pending)
{
    public bool PartiallyStaged { get; init; }
    public bool NewSource => Pending && Status == "A" && UnderSource &&
        Patch.Contains("new file mode 100644", StringComparison.Ordinal) && SafeText;
    public bool UnderSource => Path.StartsWith("src/", StringComparison.Ordinal) &&
        !Path.Split('/').Any(s => s.StartsWith('.') || s.Equals("secrets", StringComparison.OrdinalIgnoreCase));
    public bool CanAutoCommit => Pending && Status == "M" && !Path.Split('/').Any(s => s.StartsWith('.')) &&
        SafeText;

    private bool SafeText => !PartiallyStaged && _sources.Contains(System.IO.Path.GetExtension(Path)) &&
        !Patch.Contains("GIT binary patch", StringComparison.Ordinal) &&
        !Patch.Contains("new mode ", StringComparison.Ordinal);

    private static readonly HashSet<string> _sources = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".fs", ".vb", ".razor", ".xaml", ".ts", ".tsx", ".js", ".jsx", ".java", ".py", ".go", ".rs" };
}
