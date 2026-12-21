using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Publishes only reviewed stable tags, with separate actions for Git and a GitHub draft.
/// </summary>
public sealed partial class GitWorkspace
{
    private async Task<string> Publication(Project project, RepositoryRequest request, CancellationToken token)
    {
        var path = project.Path.Value;
        RequireTarget(project, request.Branch);
        var tag = request.Tag;
        const int Components = 3;
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || $"v{version.ToString(Components)}" != tag)
            throw new ArgumentException("Choose a stable vX.Y.Z tag.");
        if (request.Operation == RepositoryOperation.ReleaseBranch)
        {
            var name = $"release/{tag}";
            await Git(path, token, "branch", name, request.Head);
            return $"Created {name} at {request.Head}. Your current branch is unchanged.";
        }
        if (request.Operation == RepositoryOperation.VerifyRelease) return "Clean checkout confirmed.";
        var reference = $"refs/tags/{tag}";
        var annotated = (await Git(path, token, "rev-parse", "--verify", reference + "^{tag}")).Trim();
        if ((await Git(path, token, "rev-parse", "--verify", annotated + "^{commit}")).Trim() != request.Head)
            throw new InvalidOperationException("The selected tag does not match the reviewed revision.");
        var push = await Git(path, token, "remote", "get-url", "--push", "--all", "origin");
        var fetch = await Git(path, token, "remote", "get-url", "--all", "origin");
        var repository = _pulls.Identify(push);
        if (push.Trim().Contains('\n') || fetch.Trim().Contains('\n') || repository == null ||
            repository != _pulls.Identify(fetch)) throw new InvalidOperationException("Select one matching GitHub origin.");
        var identity = $"github.com/{repository} · {annotated}";
        if (request.Operation == RepositoryOperation.InspectTag) return identity;
        if (request.Destination != identity) throw new InvalidOperationException("Recheck the tag and remote first.");
        if (request.Operation == RepositoryOperation.PushRelease)
        {
            await Git(path, token, "-c", "push.followTags=false", "push", "--atomic", "--no-recurse-submodules",
                "origin", $"{request.Head}:refs/heads/{request.Branch}", $"{annotated}:{reference}");
            return $"Pushed {request.Branch} and {tag} to {repository}.";
        }
        if (request.Operation != RepositoryOperation.DraftRelease) throw new ArgumentException("Invalid action.");
        var remote = await Git(path, token, "ls-remote", "--refs", "origin", reference);
        if (!remote.StartsWith(annotated + "\t", StringComparison.Ordinal))
            throw new InvalidOperationException("Push the reviewed annotated tag first.");
        var result = await Run("gh", path, token, ["release", "create", tag, "--repo", $"github.com/{repository}",
            "--verify-tag", "--draft", "--generate-notes", "--title", tag]);
        if (result.ExitCode != 0) throw new IOException("Check GitHub releases before retrying. " + result.Error);
        return "Review and publish the draft on GitHub. " + result.Output.Trim();
    }
}
