using Selkie.Models.Ideas;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Reads detached board state and commits related changes atomically.
/// </summary>
public interface IBoardStore
{
    /// <summary>
    /// Reads recent incremental usage reports without command output.
    /// </summary>
    /// <param name="since">
    /// Start of the local accounting week in UTC.
    /// </param>
    IReadOnlyList<Entry> UsageSince(DateTime since) => [];

    /// <summary>
    /// Commits a project memory revision and its edited task summaries together.
    /// </summary>
    /// <param name="project">
    /// Project with updated guidance.
    /// </param>
    /// <param name="tasks">
    /// Accepted tasks with revised summary overrides.
    /// </param>
    void SaveMemory(Project project, IReadOnlyCollection<WorkItem> tasks);

    /// <summary>
    /// Registers a new checkout and its optional first discussion in one transaction.
    /// </summary>
    /// <param name="project">
    /// New project.
    /// </param>
    /// <param name="idea">
    /// Optional unsent idea.
    /// </param>
    /// <param name="cards">
    /// Optional initial tasks saved with the project.
    /// </param>
    void Register(Project project, Idea? idea, IReadOnlyList<WorkItem>? cards = null);

    /// <summary>
    /// Loads project discussions, most recently updated first.
    /// </summary>
    /// <param name="project">
    /// Registered repository.
    /// </param>
    IReadOnlyList<Idea> Ideas(ProjectId project);

    /// <summary>
    /// Commits a revised conversation with optional approved cards and queue change.
    /// </summary>
    /// <param name="idea">
    /// Next idea revision.
    /// </param>
    /// <param name="cards">
    /// New tasks linked to this revision.
    /// </param>
    /// <param name="queue">
    /// Project scheduling change, when needed.
    /// </param>
    void SaveIdea(Idea idea, IReadOnlyList<WorkItem> cards, Project? queue);

    /// <summary>
    /// Loads saved role results for one earlier attempt without reading streamed output.
    /// </summary>
    /// <param name="id">
    /// Task identifier.
    /// </param>
    /// <param name="number">
    /// Attempt number.
    /// </param>
    IReadOnlyList<EventContext> Checkpoints(WorkItemId id, int number);

    /// <summary>
    /// Loads all known repositories.
    /// </summary>
    IReadOnlyList<Project> Projects();

    /// <summary>
    /// Loads task snapshots without their potentially large transcripts.
    /// </summary>
    IReadOnlyList<WorkItem> Tasks();

    /// <summary>
    /// Returns task events in insertion order.
    /// </summary>
    /// <param name="id">
    /// Task identifier.
    /// </param>
    /// <param name="after">
    /// Exclusive event cursor.
    /// </param>
    /// <param name="limit">
    /// Maximum number of events to return.
    /// </param>
    IReadOnlyList<Entry> History(WorkItemId id, long after = 0, int limit = int.MaxValue);

    /// <summary>
    /// Returns the most recent test and delivery events in chronological order across log pages.
    /// </summary>
    /// <param name="id">
    /// Task to report.
    /// </param>
    /// <param name="attempt">
    /// Attempt whose evidence belongs in the report.
    /// </param>
    /// <param name="limit">
    /// Maximum number of matching events.
    /// </param>
    IReadOnlyList<Entry> ReportEvents(WorkItemId id, int attempt, int limit);

    /// <summary>
    /// Reads a bounded history page around an exclusive event cursor.
    /// </summary>
    /// <param name="id">
    /// Selected task.
    /// </param>
    /// <param name="cursor">
    /// Event boundary or null for the tail.
    /// </param>
    /// <param name="forward">
    /// Select rows newer than the cursor.
    /// </param>
    HistoryPage Page(WorkItemId id, long? cursor, bool forward);

    /// <summary>
    /// Saves the plan counter and its corresponding provider event.
    /// </summary>
    /// <param name="project">
    /// Project with the advanced counter.
    /// </param>
    /// <param name="entry">
    /// Usage event for this attempt.
    /// </param>
    void SaveUsage(Project project, Entry entry)
    {
        Save(project);
        Save([], entry);
    }

    /// <summary>
    /// Registers a repository or updates its defaults.
    /// </summary>
    /// <param name="project">
    /// Validated project.
    /// </param>
    void Save(Project project);

    /// <summary>
    /// Commits a task transition or reorder together with an optional history event.
    /// </summary>
    /// <param name="items">
    /// New or updated snapshots.
    /// </param>
    /// <param name="entry">
    /// Event for this transaction.
    /// </param>
    void Save(IReadOnlyCollection<WorkItem> items, Entry? entry = null);

    /// <summary>
    /// Removes the task and its transcript.
    /// </summary>
    /// <param name="item">
    /// Inactive task.
    /// </param>
    void Delete(WorkItem item);

    /// <summary>
    /// Returns task identities whose stored transcript contains the search text.
    /// </summary>
    /// <param name="text">
    /// Search phrase.
    /// </param>
    IReadOnlySet<WorkItemId> SearchHistory(string text);
}
