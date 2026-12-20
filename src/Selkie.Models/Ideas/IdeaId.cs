namespace Selkie.Models.Ideas;

/// <summary>
/// Identifies one discussion independently of other entity keys.
/// </summary>
public sealed record IdeaId
{
    /// <summary>
    /// Restores an existing identifier.
    /// </summary>
    /// <param name="value">
    /// Nonempty persisted key.
    /// </param>
    public IdeaId(Guid value)
    {
        if (value == Guid.Empty) throw new ArgumentException("An identifier is required.", nameof(value));
        Value = value;
    }

    /// <summary>
    /// Allocates a new identity.
    /// </summary>
    public static IdeaId New() => new(Guid.NewGuid());

    public Guid Value { get; }
}
