using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Abstractions;

/// <summary>
/// Reads committed board snapshots, task history and search results.
/// </summary>
public interface IBoardQueries
{
    IReadOnlyList<RateWindow> Limits { get; }
    long StateRevision { get; }

    /// <summary>
    /// Returns every task snapshot without opening execution history.
    /// </summary>
    IReadOnlyList<WorkItem> Snapshot();

    long Revision { get; }
    bool Running { get; }

    /// <summary>
    /// Returns a stable snapshot ordered for the sidebar.
    /// </summary>
    IReadOnlyList<Project> Projects();

    /// <summary>
    /// Returns the current queue followed by other board columns.
    /// </summary>
    /// <param name="project">
    /// Selected project.
    /// </param>
    IReadOnlyList<WorkItem> Tasks(ProjectId project);

    /// <summary>
    /// Loads the selected transcript on demand.
    /// </summary>
    /// <param name="id">
    /// Task identifier.
    /// </param>
    /// <param name="after">
    /// Last event already observed, or zero to read from the beginning.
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
    /// Finds tasks by project, text, status, priority or saved transcript.
    /// </summary>
    /// <param name="text">
    /// User search phrase.
    /// </param>
    IReadOnlyList<WorkItem> Search(string text);
}
