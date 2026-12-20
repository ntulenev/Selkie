using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Lists the signed-in provider's current execution choices.
/// </summary>
public interface IModelCatalog
{
    /// <summary>
    /// Reads available models and reasoning levels without starting a turn.
    /// </summary>
    /// <param name="token">
    /// Cancels discovery.
    /// </param>
    Task<IReadOnlyList<AgentModel>> ListAsync(CancellationToken token);
}
