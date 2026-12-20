using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// One attempt connected to a live board task.
/// </summary>
/// <param name="Project">
/// Repository and default instructions.
/// </param>
/// <param name="Item">
/// Task including any saved thread.
/// </param>
/// <param name="Thread">
/// Persists a newly opened session before starting work.
/// </param>
/// <param name="Log">
/// Appends an event to the transcript.
/// </param>
/// <param name="Ask">
/// Suspends execution until the user responds or cancels.
/// </param>
public sealed record Attempt(Project Project, WorkItem Item, Action<string> Thread,
    Action<string, string> Log, Func<Block, string, Task<HumanReply>> Ask);
