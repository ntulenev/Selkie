namespace Selkie.Models.Board;

/// <summary>
/// Identifies one task independently of other entity keys.
/// </summary>
public sealed record WorkItemId
{
    /// <summary>
    /// Restores an existing identifier.
    /// </summary>
    /// <param name="value">
    /// Nonempty persisted key.
    /// </param>
    public WorkItemId(Guid value)
    {
        if (value == Guid.Empty) throw new ArgumentException("An identifier is required.", nameof(value));
        Value = value;
    }

    /// <summary>
    /// Allocates a new identity.
    /// </summary>
    public static WorkItemId New() => new(Guid.NewGuid());

    public Guid Value { get; }
}
