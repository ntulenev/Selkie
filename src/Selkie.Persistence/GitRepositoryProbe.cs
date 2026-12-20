using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Recognizes Git checkouts and linked worktrees without running repository code.
/// </summary>
public sealed class GitRepositoryProbe : IRepositoryProbe
{
    /// <inheritdoc/>
    public bool Exists(RepositoryPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var metadata = Path.Combine(path.Value, ".git");
        if (File.Exists(metadata))
        {
            using var reader = File.OpenText(metadata);
            var line = reader.ReadLine();
            if (line == null || !line.StartsWith(GIT_DIRECTORY, StringComparison.Ordinal)) return false;
            var target = line[GIT_DIRECTORY.Length..].Trim();
            if (target.Length == 0) return false;
            metadata = Path.GetFullPath(target, path.Value);
        }
        return File.Exists(Path.Combine(metadata, "HEAD"));
    }

    private const string GIT_DIRECTORY = "gitdir:";
}
