using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Keeps committed attempt boundaries reachable without moving user branches or staging files.
/// </summary>
public sealed partial class GitWorkspace
{
    /// <inheritdoc/>
    public async Task<string> CheckpointAsync(Project project, WorkItem card, CancellationToken token)
    {
        var root = project.Path.Value;
        var head = (await Git(root, token, "rev-parse", "--verify", "HEAD")).Trim();
        var key = $"{PointsPrefix}{card.Id.Value:N}/{card.Attempt}";
        await Git(root, token, "update-ref", key, head, "");
        return $"{head} · committed files only" + (await Clean(root, token) ? "" : " · local edits excluded");
    }

    /// <inheritdoc/>
    public async Task<string> RepositoryAsync(Project project, RepositoryRequest request, CancellationToken token)
    {
        var root = project.Path.Value;
        if (new RepositoryPath((await Git(root, token, "rev-parse", "--show-toplevel")).Trim()) != project.Path)
            throw new InvalidOperationException("Select the project checkout root.");
        var head = (await Git(root, token, "rev-parse", "--verify", "HEAD")).Trim();
        var branch = (await Git(root, token, "branch", "--show-current")).Trim();
        if (request.Operation == RepositoryOperation.Points)
        {
            var points = await Git(root, token, "for-each-ref", "--sort=-creatordate", "--count=1000",
                "--format=%(objectname) %(refname)", PointsPrefix);
            return $"{head} {branch}\n{points}";
        }
        if (request.Head != head || request.Branch != branch)
            throw new InvalidOperationException("The branch or revision changed. Refresh first.");
        if (request.Operation == RepositoryOperation.Compare)
        {
            RequireCommit(request.From);
            RequireCommit(request.To);
            return await Git(root, token, "diff", "--no-ext-diff", "--no-textconv", "--stat", "--patch",
                request.From, request.To, "--");
        }
        if (branch.Length == 0 || !await Clean(root, token))
            throw new InvalidOperationException("Select a named branch and commit or set aside local edits first.");
        if (request.Operation is RepositoryOperation.ReleaseBranch or RepositoryOperation.InspectTag or
            RepositoryOperation.PushRelease or RepositoryOperation.DraftRelease or RepositoryOperation.VerifyRelease)
            return await Publication(project, request, token);
        switch (request.Operation)
        {
            case RepositoryOperation.Integrate:
                RequireCommit(request.From);
                RequireCommit(request.To);
                var suffix = $"integration-{Guid.NewGuid():N}";
                var path = Path.Combine(root, "..", ".selkie-worktrees", suffix);
                path = Path.GetFullPath(path);
                await Git(root, token, "worktree", "add", "-b", $"selkie/{suffix}", path, head);
                try
                {
                    foreach (var revision in new[] { request.From, request.To }.Distinct())
                        await Git(path, token, "merge", "--no-edit", "--no-ff", revision);
                    return path;
                }
                catch (IOException error)
                {
                    throw new IOException($"Inspect the isolated merge in {path}. {error.Message}");
                }
            case RepositoryOperation.Experiment:
            case RepositoryOperation.Restore:
                RequireCommit(request.From);
                var prefix = request.Operation == RepositoryOperation.Restore ? "restore" : "experiment";
                var name = $"selkie/{prefix}-{Guid.NewGuid():N}";
                await Git(root, token, "switch", "--no-overwrite-ignore", "-c", name, request.From);
                return $"Opened {name} at {request.From}. Return with git switch {branch}.";
            case RepositoryOperation.RevertTask:
                var card = request.Card!;
                var tip = await MergedBranch(root, card, token);
                if (tip != request.From ||
                    (await Git(root, token, "rev-list", "--parents", "-1", tip)).Trim() != $"{tip} {card.BaseRevision}")
                    throw new InvalidOperationException("Choose the exact merged tip of a single-commit task.");
                var recovery = $"selkie/revert-{Guid.NewGuid():N}";
                await Git(root, token, "switch", "-c", recovery, head);
                try { await Git(root, token, "revert", "--no-edit", tip); }
                catch (IOException ex)
                {
                    throw new IOException($"Inspect {recovery}. Resolve conflicts or run git revert --abort. " +
                        ex.Message, ex);
                }
                return $"Reverted {tip} on {recovery}. The original card and branch are unchanged.";
            default: throw new ArgumentOutOfRangeException(nameof(request));
        }
    }

    private static void RequireCommit(string value)
    {
        if (value.Length is not (Sha1Length or Sha256Length) || !value.All(char.IsAsciiHexDigit))
            throw new ArgumentException("Select a full Git commit identifier.");
    }

    internal const string PointsPrefix = "refs/selkie/checkpoints/";
    private const int Sha1Length = 40;
    private const int Sha256Length = 64;
}
