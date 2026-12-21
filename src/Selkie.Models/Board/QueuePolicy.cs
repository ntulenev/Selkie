using Selkie.Models.Projects;

namespace Selkie.Models.Board;

/// <summary>
/// Selects runnable tasks while respecting review gates, checkout isolation and roadmap ownership.
/// </summary>
public static class QueuePolicy
{
    /// <summary>
    /// Checks whether a task can share the project checkout with the current workers.
    /// </summary>
    /// <param name="project">
    /// Scheduling defaults.
    /// </param>
    /// <param name="candidate">
    /// Task about to run.
    /// </param>
    /// <param name="active">
    /// Active tasks for this project.
    /// </param>
    public static bool CanShare(Project project, WorkItem candidate, IReadOnlyCollection<WorkItem> active)
    {
        if (candidate.ProjectId != project.Id || active.Count >= project.MaxConcurrency) return false;
        if (active.Count == 0) return true;
        if (!project.UseWorktrees || candidate.Attempt > 0 && !candidate.Isolated) return false;
        return active.All(item => !Overlaps(item, candidate) && (item.Attempt == 0 || item.Isolated) && (candidate.Roadmap.Length == 0 ||
            !item.Roadmap.Equals(candidate.Roadmap, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Detects likely contention when both tasks name the same source file, including relative paths.
    /// </summary>
    /// <param name="first">
    /// First card.
    /// </param>
    /// <param name="second">
    /// Other candidate.
    /// </param>
    public static bool Overlaps(WorkItem first, WorkItem second)
    {
        var names = Names(first).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.Count > 0 && Names(second).Any(names.Contains);

        static IEnumerable<string> Names(WorkItem card) => _source.Matches(card.Title + "\n" + card.Description)
            .Select(m => m.Value);
    }

    /// <summary>
    /// Reserves capacity within one ordered batch before launching its tasks.
    /// </summary>
    /// <param name="project">
    /// Queue settings.
    /// </param>
    /// <param name="items">
    /// All tasks indexed by identifier.
    /// </param>
    /// <param name="workers">
    /// Identifiers of active task sessions.
    /// </param>
    /// <param name="selection">
    /// Optional approved batch. Other tasks still count toward capacity and review holds.
    /// </param>
    public static IReadOnlyList<WorkItem> Select(Project project, IReadOnlyDictionary<WorkItemId, WorkItem> items,
        IEnumerable<WorkItemId> workers, IReadOnlySet<WorkItemId>? selection = null)
    {
        if (project.QueuePaused) return [];
        var active = workers.Select(id => items[id]).Where(t => t.ProjectId == project.Id).ToList();
        if (active.Count >= project.MaxConcurrency) return [];
        var tasks = items.Values.Where(item => item.ProjectId == project.Id).ToArray();
        if (project.WaitForReview && tasks.Any(t => t.Stage == Stage.Review)) return [];
        var batch = new List<WorkItem>();
        foreach (var task in tasks.Where(t => t.Stage == Stage.Todo && (selection == null || selection.Contains(t.Id)))
            .OrderByDescending(t => t.Priority).ThenBy(t => t.Position))
        {
            if (!Ready(task, items) || !CanShare(project, task, active)) continue;
            batch.Add(task);
            // New tasks inherit isolation only when their first attempt starts.
            active.Add(task);
            if (active.Count == project.MaxConcurrency) break;
        }
        return batch.ToArray();
    }

    /// <summary>
    /// Requires accepted prerequisites from the same project.
    /// </summary>
    /// <param name="task">
    /// Candidate task.
    /// </param>
    /// <param name="items">
    /// Board tasks indexed by identifier.
    /// </param>
    public static bool Ready(WorkItem task, IReadOnlyDictionary<WorkItemId, WorkItem> items) =>
        task.Dependencies.All(id => items.TryGetValue(id, out var other) &&
            other.ProjectId == task.ProjectId && other.Stage == Stage.Done);

    private static readonly System.Text.RegularExpressions.Regex _source =
        new(@"\b[\w.-]{1,140}\.(?:cs|xaml|csproj|slnx|json|razor|js|ts|tsx|py|rs|go|sql)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase |
            System.Text.RegularExpressions.RegexOptions.NonBacktracking);
}
