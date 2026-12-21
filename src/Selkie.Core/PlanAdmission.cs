using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Applies the project and run review gates before both recovery and ordinary scheduling.
/// </summary>
internal static class PlanAdmission
{
    internal static bool CanDispatch(Project project, PlanMode mode, IEnumerable<WorkItem> tasks,
        IReadOnlySet<WorkItemId> selection, IReadOnlySet<WorkItemId> recovering, int active)
    {
        var serial = mode != PlanMode.Autonomous;
        if (project.QueuePaused || serial && active != 0) return false;
        foreach (var task in tasks)
        {
            if (task.ProjectId != project.Id) continue;
            if (project.WaitForReview && task.Stage == Stage.Review) return false;
            if (!serial || !selection.Contains(task.Id)) continue;
            if (task.Stage == Stage.Review || task.Stage == Stage.Blocked &&
                (!recovering.Contains(task.Id) || !task.CanRecover)) return false;
        }
        return true;
    }
}
