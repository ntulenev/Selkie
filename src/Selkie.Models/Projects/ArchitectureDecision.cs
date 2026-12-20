namespace Selkie.Models.Projects;

/// <summary>
/// A dated project decision and the reason it was made, retained after retirement.
/// </summary>
public sealed record ArchitectureDecision
{
    /// <summary>
    /// Checks that the recorded decision is complete and dates are chronological.
    /// </summary>
    public void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(Reason);
        if (Title.Length > MAX_TITLE || Reason.Length > MAX_REASON)
            throw new ArgumentException($"Limit each decision to {MAX_TITLE} characters and its reason to {MAX_REASON}.");
        if (Recorded == default || Retired < Recorded)
            throw new ArgumentException("Retirement cannot precede a decision.");
    }

    public required string Title { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset Recorded { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? Retired { get; init; }
    public const int MAX_TITLE = 140;
    public const int MAX_REASON = 900;
}
