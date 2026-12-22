namespace Selkie.Models.Projects;

/// <summary>
/// A proposed local annotated tag bound to an exact checkout and revision.
/// </summary>
/// <param name="ProjectId">
/// Repository identity.
/// </param>
/// <param name="Branch">
/// Current local branch.
/// </param>
/// <param name="Revision">
/// Full commit ID.
/// </param>
/// <param name="Previous">
/// Highest reachable stable tag or an empty string.
/// </param>
/// <param name="Tag">
/// Proposed next stable tag.
/// </param>
/// <param name="Notes">
/// Local changes since the previous tag.
/// </param>
public sealed record ReleasePlan(ProjectId ProjectId, string Branch, string Revision, string Previous,
    string Tag, string Notes)
{
    /// <summary>
    /// Suggests a stable increment from conventional first-parent commit subjects.
    /// </summary>
    public ReleaseBump Suggest()
    {
        var subjects = Notes.Split('\n').Select(line => line[(line.IndexOf(' ') + 1)..]).ToArray();
        if (subjects.Any(s => s.Contains("BREAKING CHANGE", StringComparison.OrdinalIgnoreCase) ||
            System.Text.RegularExpressions.Regex.IsMatch(s, @"^[\w-]+(?:\([^)]+\))?!:"))) return ReleaseBump.Major;
        return subjects.Any(s => s.StartsWith("feat:", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("feat(", StringComparison.OrdinalIgnoreCase) ||
            s.StartsWith("Merge feature/", StringComparison.OrdinalIgnoreCase))
            ? ReleaseBump.Minor : ReleaseBump.Patch;
    }

    /// <summary>
    /// Selects the highest canonical stable vX.Y.Z tag and increments it.
    /// </summary>
    /// <param name="tags">
    /// Reachable tag names.
    /// </param>
    /// <param name="bump">
    /// Requested increment.
    /// </param>
    public static (string Previous, string Tag) Next(IEnumerable<string> tags, ReleaseBump bump)
    {
        Version? current = null;
        foreach (var tag in tags)
        {
            if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var value) ||
                value.Build < 0 || value.Revision >= 0 || $"v{value}" != tag) continue;
            if (value > current) current = value;
        }
        var previous = current == null ? "" : $"v{current}";
        current ??= new Version(0, 0, 0);
        var next = bump switch
        {
            ReleaseBump.Major => new Version(checked(current.Major + 1), 0, 0),
            ReleaseBump.Minor => new Version(current.Major, checked(current.Minor + 1), 0),
            ReleaseBump.Patch => new Version(current.Major, current.Minor, checked(current.Build + 1)),
            _ => throw new ArgumentOutOfRangeException(nameof(bump))
        };
        return (previous, $"v{next}");
    }
}
