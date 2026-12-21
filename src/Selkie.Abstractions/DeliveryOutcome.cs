namespace Selkie.Abstractions;

/// <summary>
/// Records whether a task needs review, was verified, or requires a project pause after merging.
/// </summary>
public sealed record DeliveryOutcome
{
    private DeliveryOutcome() { }

    /// <summary>
    /// Records a failure after Git changed the target branch.
    /// </summary>
    /// <param name="reason">
    /// Failure during target verification.
    /// </param>
    public static DeliveryOutcome Interrupted(string reason) => new() { VerificationError = reason };

    /// <summary>
    /// Keeps the verified merge when the optional worktree cleanup did not finish.
    /// </summary>
    /// <param name="reason">
    /// Cleanup diagnostic to append to the final delivery event.
    /// </param>
    public static DeliveryOutcome CleanupFailed(string reason) => Verified with { CleanupWarning = reason };

    public static DeliveryOutcome Review { get; } = new();
    public static DeliveryOutcome Verified { get; } = new() { Accepted = true };
    public bool Accepted { get; private init; }
    public string? CleanupWarning { get; private init; }
    public string? VerificationError { get; private init; }
}
