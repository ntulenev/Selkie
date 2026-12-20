using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>One attempt connected to a live board task.</summary>
/// <param name="Project">Repository and default instructions.</param>
/// <param name="Item">Task including any saved thread.</param>
/// <param name="Thread">Persists a newly opened session before starting work.</param>
/// <param name="Log">Appends an event to the transcript.</param>
/// <param name="Ask">Suspends execution until the user responds or cancels.</param>
public sealed record Attempt(Project Project, WorkItem Item, Action<string> Thread,
    Action<string, string> Log, Func<Block, string, Task<string>> Ask);

/// <summary>Runs a task in the user's repository and returns its final answer.</summary>
public interface ICodingAgent
{
    /// <summary>Starts or resumes a coding session.</summary>
    /// <param name="attempt">Task and live callbacks.</param>
    /// <param name="token">Cancellation for this execution only.</param>
    Task<string> ExecuteAsync(Attempt attempt, CancellationToken token);
}

/// <summary>Indicates a failed turn, distinct from a transport or configuration error.</summary>
/// <param name="message">Agent-reported failure.</param>
public sealed class TurnFailedException(string message) : Exception(message);
