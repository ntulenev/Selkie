using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Projects a single cross-project snapshot without reading any task transcripts.
/// </summary>
public sealed partial class DashboardViewModel : ObservableObject
{
    internal void Update(IReadOnlyList<Project> projects, IReadOnlyList<WorkItem> items)
    {
        var groups = items.ToLookup(t => t.ProjectId);
        Projects = projects.Select(p => new ProjectProgress(p, groups[p.Id].ToArray())).ToArray();
        var owners = projects.ToDictionary(p => p.Id);
        Grants = items.Where(t => t.FullAccess).OrderBy(t => t.Stage == Stage.Done)
            .ThenBy(t => owners[t.ProjectId].Name).ThenBy(t => t.Position)
            .Select(t => new TaskAlert(owners[t.ProjectId], t)).ToArray();
        Running = items.Where(t => t.Stage == Stage.InProgress).OrderBy(t => t.StartedAt)
            .Select(t => new TaskAlert(owners[t.ProjectId], t)).ToArray();
        Stats = [
            new("In progress", Running.Length, "#53DCE5"),
            new("Queued", items.Count(t => t.Stage == Stage.Todo), "#B1C6EC"),
            new("Blocked", items.Count(t => t.Stage == Stage.Blocked), "#FFBB89"),
            new("Review", items.Count(t => t.Stage == Stage.Review), "#C8AAFF")
        ];
    }

    [ObservableProperty] public partial DashboardCount[] Stats { get; set; } = [];
    [ObservableProperty] public partial TaskAlert[] Grants { get; set; } = [];
    public bool Idle => Running.Length == 0;
    [NotifyPropertyChangedFor(nameof(Idle))]
    [ObservableProperty] public partial TaskAlert[] Running { get; set; } = [];
    [ObservableProperty] public partial ProjectProgress[] Projects { get; set; } = [];
}
