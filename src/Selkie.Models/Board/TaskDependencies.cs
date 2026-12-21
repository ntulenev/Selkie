namespace Selkie.Models.Board;

/// <summary>
/// Checks prerequisite ownership and cycles across edited cards and their existing prerequisites.
/// </summary>
public static class TaskDependencies
{
    /// <summary>
    /// Checks the proposed dependency graph without recursing through long imported chains.
    /// </summary>
    /// <param name="changes">
    /// New or replacement cards.
    /// </param>
    /// <param name="current">
    /// Existing cards, omitted when validating an entire board.
    /// </param>
    public static void Validate(IReadOnlyCollection<WorkItem> changes,
        IReadOnlyDictionary<WorkItemId, WorkItem>? current = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var proposed = changes.ToDictionary(item => item.Id);
        var complete = new HashSet<WorkItemId>();
        var visiting = new HashSet<WorkItemId>();
        var stack = new Stack<(WorkItem Item, bool Leaving)>();
        foreach (var root in changes)
        {
            stack.Push((root, false));
            while (stack.TryPop(out var frame))
            {
                var item = frame.Item;
                if (frame.Leaving)
                {
                    visiting.Remove(item.Id);
                    complete.Add(item.Id);
                    continue;
                }
                if (complete.Contains(item.Id)) continue;
                if (!visiting.Add(item.Id)) throw new ArgumentException("Dependencies form a cycle.");
                stack.Push((item, true));
                foreach (var id in item.Dependencies)
                {
                    ArgumentNullException.ThrowIfNull(id);
                    var other = proposed.GetValueOrDefault(id) ?? current?.GetValueOrDefault(id);
                    if (other == null || other.ProjectId != item.ProjectId)
                        throw new ArgumentException("Dependencies must belong to this project.");
                    stack.Push((other, false));
                }
            }
        }
    }
}
