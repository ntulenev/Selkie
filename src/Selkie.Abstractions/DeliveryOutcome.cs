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

    public static DeliveryOutcome Review { get; } = new();
    public static DeliveryOutcome Verified { get; } = new() { Accepted = true };
    public bool Accepted { get; private init; }
    public string? VerificationError { get; private init; }
}
