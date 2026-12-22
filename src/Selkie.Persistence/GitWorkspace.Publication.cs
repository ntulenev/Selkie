using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Publishes only reviewed stable tags, with separate actions for Git and a GitHub draft.
/// </summary>
public sealed partial class GitWorkspace
{
    internal GitWorkspace(IPullRequestProvider pulls,
        Func<string, string, CancellationToken, string[], Task<(int ExitCode, string Output, string Error)>> releaseCommand)
        : this(pulls) => _releaseCommand = releaseCommand;

    internal async Task<string> Publication(Project project, RepositoryRequest request, CancellationToken token)
    {
        var path = project.Path.Value;
        async Task<string> ReleaseGit(params string[] args)
        {
            var response = await _releaseCommand("git", path, token, args);
            if (response.ExitCode != 0) throw new IOException($"Git {args[0]} failed. {response.Error}");
            return response.Output;
        }

        RequireTarget(project, request.Branch);
        var tag = request.Tag;
        const int Components = 3;
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || $"v{version.ToString(Components)}" != tag)
            throw new ArgumentException("Choose a stable vX.Y.Z tag.");
        if (request.Operation == RepositoryOperation.ReleaseBranch)
        {
            var name = $"release/{tag}";
            await ReleaseGit("branch", name, request.Head);
            return $"Created {name} at {request.Head}. Your current branch is unchanged.";
        }
        if (request.Operation == RepositoryOperation.VerifyRelease) return "Clean checkout confirmed.";
        var reference = $"refs/tags/{tag}";
        var annotated = (await ReleaseGit("rev-parse", "--verify", reference + "^{tag}")).Trim();
        if ((await ReleaseGit("rev-parse", "--verify", annotated + "^{commit}")).Trim() != request.Head)
            throw new InvalidOperationException("The selected tag does not match the reviewed revision.");
        var push = await ReleaseGit("remote", "get-url", "--push", "--all", "origin");
        var fetch = await ReleaseGit("remote", "get-url", "--all", "origin");
        var repository = _pulls.Identify(push);
        if (push.Trim().Contains('\n') || fetch.Trim().Contains('\n') || repository == null ||
            repository != _pulls.Identify(fetch)) throw new InvalidOperationException("Select one matching GitHub origin.");
        var identity = $"github.com/{repository} · {annotated}";
        if (request.Operation == RepositoryOperation.InspectTag) return identity;
        if (request.Destination != identity) throw new InvalidOperationException("Recheck the tag and remote first.");
        if (request.Operation == RepositoryOperation.PushRelease)
        {
            await ReleaseGit("-c", "push.followTags=false", "push", "--atomic", "--no-recurse-submodules",
                "origin", $"{request.Head}:refs/heads/{request.Branch}", $"{annotated}:{reference}");
            return $"Pushed {request.Branch} and {tag} to {repository}.";
        }
        if (request.Operation != RepositoryOperation.DraftRelease) throw new ArgumentException("Invalid action.");
        var remote = await ReleaseGit("ls-remote", "--refs", "origin", reference);
        if (!remote.StartsWith(annotated + "\t", StringComparison.Ordinal))
            throw new InvalidOperationException("Push the reviewed annotated tag first.");
        var result = await _releaseCommand("gh", path, token, ["release", "create", tag, "--repo", $"github.com/{repository}",
            "--verify-tag", "--draft", "--generate-notes", "--title", tag]);
        if (result.ExitCode != 0) throw new IOException("Check GitHub releases before retrying. " + result.Error);
        return "Review and publish the draft on GitHub. " + result.Output.Trim();
    }

    private readonly Func<string, string, CancellationToken, string[], Task<(int ExitCode, string Output, string Error)>>
        _releaseCommand = (tool, path, token, args) => Run(tool, path, token, args);
}
