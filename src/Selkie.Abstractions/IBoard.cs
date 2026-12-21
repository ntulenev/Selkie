namespace Selkie.Abstractions;

/// <summary>
/// Application operations available to desktop clients without storage or agent access.
/// </summary>
public interface IBoard : IProjectCommands, ITaskCommands, IScheduling, IProjectMemory, IIdeaPlanning, IRepositoryOperations
{
}
