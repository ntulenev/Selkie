namespace Selkie.Abstractions;

/// <summary>
/// Decodes structured agent output before the board makes scheduling and review decisions.
/// </summary>
public interface IAgentResponses
{
    /// <summary>
    /// Reads ordered proposals without assigning permissions or local workflows.
    /// </summary>
    /// <param name="answer">
    /// Raw planning response.
    /// </param>
    IReadOnlyList<ProposedTask> ReadPlan(string answer);

    /// <summary>
    /// Returns a verdict only for a complete and unambiguous response.
    /// </summary>
    /// <param name="answer">
    /// Raw review response.
    /// </param>
    ReviewVerdict? ReadVerdict(string answer);
}
