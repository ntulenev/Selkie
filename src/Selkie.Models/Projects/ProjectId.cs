namespace Selkie.Models.Projects;

/// <summary>
/// Identifies one repository independently of other entity keys.
/// </summary>
public sealed record ProjectId
{
    /// <summary>
    /// Restores an existing identifier.
    /// </summary>
    /// <param name="value">
    /// Nonempty persisted key.
    /// </param>
    public ProjectId(Guid value)
    {
        if (value == Guid.Empty) throw new ArgumentException("An identifier is required.", nameof(value));
        Value = value;
    }

    /// <summary>
    /// Allocates a new identity.
    /// </summary>
    public static ProjectId New() => new(Guid.NewGuid());

    public Guid Value { get; }
}
