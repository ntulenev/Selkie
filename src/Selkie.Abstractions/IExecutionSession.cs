namespace Selkie.Abstractions;

/// <summary>
/// Session state visible to a workflow without access to the board or cancellation source.
/// </summary>
public interface IExecutionSession
{
    /// <summary>
    /// Starts the inactivity timer for this attempt.
    /// </summary>
    /// <param name="option">
    /// Project timeout selection.
    /// </param>
    void Watch(int option);

    bool Resume { get; }
    bool Waiting { get; }
    string? LastMessage { get; }
}
