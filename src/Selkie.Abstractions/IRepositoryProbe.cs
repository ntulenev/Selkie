using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Checks whether a repository can be used for execution.
/// </summary>
public interface IRepositoryProbe
{
    /// <summary>
    /// Checks the working directory at registration and again before launch.
    /// </summary>
    /// <param name="path">
    /// Normalized checkout root.
    /// </param>
    bool Exists(RepositoryPath path);
}
