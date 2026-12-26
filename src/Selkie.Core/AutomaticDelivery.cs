using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Compares reviewed changes with the resulting commit and verifies the merged target checkout.
/// </summary>
/// <param name="git">
/// Project and worktree commands.
/// </param>
/// <param name="verifier">
/// Target checkout checks.
/// </param>
public sealed class AutomaticDelivery(IGitWorkspace git, IVerifier verifier) : IAutomaticDelivery
{
    /// <inheritdoc/>
    public async Task<DeliveryOutcome> DeliverAsync(Project project, WorkItem review,
        IReadOnlyList<WorkItem> dependencies, Action reserve, Action<string, string> log, CancellationToken token)
    {
        if (!project.Policy.AutoCommit || !review.Isolated || review.Attempt != 1 || review.Stage != Stage.Review)
            return DeliveryOutcome.Review;
        var snapshot = await TryLocalAsync(GitAction.Inspect, null);
        if (snapshot == null) return DeliveryOutcome.Review;
        if (snapshot.Commit != review.BaseRevision || snapshot.Files.Count == 0 ||
            snapshot.Files.Any(file => !file.CanAutoCommit && !(project.Policy.AllowNewSource && file.NewSource)))
        {
            log("Delivery", "Auto-commit skipped. Inspect all pending files manually.");
            return DeliveryOutcome.Review;
        }
        try { reserve(); }
        catch (InvalidOperationException error) when (!token.IsCancellationRequested)
        {
            log("Delivery", $"Auto-commit skipped. {error.Message} Review the pending files manually.");
            return DeliveryOutcome.Review;
        }
        var commit = await TryLocalAsync(GitAction.Commit, snapshot);
        if (commit == null) return DeliveryOutcome.Review;
        log("Delivery", $"Created local commit {commit.Commit}.");
        if (!Eligible(project, review, snapshot, commit)) return DeliveryOutcome.Review;

        // Only failures known to precede a merge can fall back to ordinary review.
        if (dependencies.Count > 0) await git.CheckDependenciesAsync(project, null, dependencies, token);
        var preflight = await TryLocalAsync(GitAction.CheckMerge, commit);
        if (preflight == null) return DeliveryOutcome.Review;
        if (preflight.HasConflicts)
        {
            log("Delivery", $"Auto-merge skipped. Resolve conflicts in Git. {preflight.Conflicts}");
            return DeliveryOutcome.Review;
        }
        var merged = await git.GitAsync(project, review, GitAction.Merge, commit, token);
        if (!merged.CanCleanup || merged.TargetCommit != commit.Commit || merged.HasConflicts)
            throw new InvalidOperationException("Inspect the project branch before continuing.");
        try
        {
            log("Delivery", $"Merged {commit.Commit}. To undo after inspecting Git, run " +
                $"git revert {commit.Commit} on {merged.Target}.");
            await verifier.VerifyAsync(project, log, token);
            var current = await git.GitAsync(project, review, GitAction.Inspect, null, token);
            if (current.TargetDirty || !current.Matches(merged))
                return DeliveryOutcome.Interrupted("The merged checkout changed during verification.");
        }
        catch (Exception error) { return DeliveryOutcome.Interrupted(error.Message); }

        if (project.Policy.CleanMerged)
        {
            try { await git.GitAsync(project, review, GitAction.Cleanup, merged, token); }
            catch (Exception error) when (error is IOException or InvalidOperationException or
                OperationCanceledException or UnauthorizedAccessException or TimeoutException)
            {
                // A cancelled session can no longer append log events. Carry the warning to the board commit.
                return DeliveryOutcome.CleanupFailed(error.Message);
            }
        }
        return DeliveryOutcome.Verified;

        async Task<GitReview?> TryLocalAsync(GitAction action, GitReview? expected)
        {
            try { return await git.GitAsync(project, review, action, expected, token); }
            catch (Exception error) when (!token.IsCancellationRequested && error is IOException or
                InvalidDataException or InvalidOperationException or UnauthorizedAccessException or
                TimeoutException or System.ComponentModel.Win32Exception)
            {
                var step = action switch
                {
                    GitAction.Inspect => "inspection",
                    GitAction.Commit => "commit",
                    _ => "merge check"
                };
                log("Delivery", $"Automatic {step} stopped before merge. Inspect the worktree and branch. {error.Message}");
                return null;
            }
        }
    }

    private static bool Eligible(Project project, WorkItem item, GitReview snapshot, GitReview commit) =>
        project.Policy.AutoMerge && !project.ReviewWithCodex && !item.FullAccess &&
        commit.TargetCommit == item.BaseRevision && commit.Files.Count == snapshot.Files.Count &&
        commit.Files.Count <= AUTO_FILES && commit.Diff.Length <= AUTO_SIZE &&
        commit.Files.All(file => !file.Pending && file.UnderSource &&
            snapshot.Files.Any(original => original.Path == file.Path && original.Patch == file.Patch));

    private const int AUTO_FILES = 5;
    private const int AUTO_SIZE = 32000;
}
