namespace Selkie.Models.Workflows;

/// <summary>
/// Directed transition taken on success or on a bounded negative outcome.
/// </summary>
/// <param name="From">
/// Source node identifier.
/// </param>
/// <param name="To">
/// Destination node identifier.
/// </param>
/// <param name="Failure">
/// Selects the negative outcome.
/// </param>
public sealed record GraphLink(int From, int To, bool Failure = false)
{
    /// <summary>
    /// Creates an empty link for data binding during YAML import.
    /// </summary>
    public GraphLink() : this(0, 0) { }
}
