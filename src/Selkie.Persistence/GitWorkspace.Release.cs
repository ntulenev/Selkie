using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Previews a local stable release and rechecks the reviewed commit before creating a non-replacing tag.
/// </summary>
public sealed partial class GitWorkspace
{
    /// <inheritdoc/>
    public async Task<ReleasePlan> ReleaseAsync(Project project, ReleaseBump bump, ReleasePlan? confirmed,
        CancellationToken token)
    {
        var path = project.Path.Value;
        if (new RepositoryPath((await Git(path, token, "rev-parse", "--show-toplevel")).Trim()) != project.Path)
            throw new InvalidOperationException("Select the project checkout root.");
        var branch = (await Git(path, token, "branch", "--show-current")).Trim();
        RequireTarget(project, branch);
        if (!await Clean(path, token)) throw new InvalidOperationException("Commit or set aside local edits first.");
        var head = (await Git(path, token, "rev-parse", "--verify", "HEAD")).Trim();
        var tags = await Git(path, token, "tag", "--merged", head, "--list", "v*");
        var (previous, tag) = ReleasePlan.Next(tags.Split('\n', StringSplitOptions.TrimEntries), bump);
        if ((await Git(path, token, "tag", "--list", tag)).Trim().Length != 0)
            throw new InvalidOperationException($"Tag {tag} already exists on another branch.");
        var range = previous.Length == 0 ? head : $"refs/tags/{previous}..{head}";
        var notes = (await Git(path, token, "log", "--first-parent", "--format=%h %s", range)).Trim();
        if (notes.Length == 0) throw new InvalidOperationException("There are no new commits to release.");
        var plan = new ReleasePlan(project.Id, branch, head, previous, tag, notes);
        if (confirmed == null) return plan;
        if (plan != confirmed || (await Git(path, token, "rev-parse", "HEAD")).Trim() != head ||
            (await Git(path, token, "branch", "--show-current")).Trim() != branch || !await Clean(path, token))
            throw new InvalidOperationException("The release changed. Preview the current version again.");
        token.ThrowIfCancellationRequested();
        await Git(path, token, "tag", "-a", tag, "-m", $"Release {tag}", head);
        return plan;
    }
}
