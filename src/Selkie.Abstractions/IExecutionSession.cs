namespace Selkie.Abstractions;

/// <summary>
/// Session state visible to a workflow without access to the board or cancellation source.
/// </summary>
public interface IExecutionSession
{
    /// <summary>
    /// Starts the inactivity timer or suspends it for a zero selection.
    /// </summary>
    /// <param name="option">
    /// Project timeout selection.
    /// </param>
    void Watch(int option);

    /// <summary>
    /// Resets the active timer when an agent reports progress.
    /// </summary>
    void Touch();

    bool Resume { get; }
    bool Waiting { get; }
    string? LastMessage { get; }
}
