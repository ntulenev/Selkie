using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Per-project queue and completion summary for Overview.
/// </summary>
public sealed class ProjectProgress
{
    internal ProjectProgress(Project project, WorkItem[] tasks)
    {
        Project = project;
        Total = tasks.Length;
        Completed = tasks.Count(t => t.Stage == Stage.Done);
        var queued = tasks.Count(t => t.Stage == Stage.Todo);
        var state = project.QueuePaused ? "   ·   paused" :
            project.WaitForReview && tasks.Any(t => t.Stage == Stage.Review) ? "   ·   waiting for review" : "";
        Summary = $"{Completed} of {Total} done   ·   {queued} queued{state}";
    }

    public Project Project { get; }
    public int Completed { get; }
    public int Total { get; }
    public string Summary { get; }
}
