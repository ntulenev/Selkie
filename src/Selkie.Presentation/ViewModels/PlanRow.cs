using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Editable proposed task with human-readable prerequisite numbers.
/// </summary>
public sealed class PlanRow
{
    internal static PlanRow[] Create(IReadOnlyList<ProposedTask> proposal, Project project,
        IReadOnlyList<AgentModel> models)
    {
        var rows = new PlanRow[proposal.Count];
        for (var index = 0; index < rows.Length; index++)
        {
            var task = proposal[index];
            var row = rows[index] = new PlanRow
            {
                Title = task.Title, Description = task.Description, Priority = task.Priority,
                Model = task.Model, Effort = task.Effort, Roadmap = task.Roadmap,
                DependsOn = task.DependsOn.ToArray()
            };
            row.Number = index + 1;
            var model = models.FirstOrDefault(m => m.Id == row.Model);
            var effort = model?.Efforts.Contains(row.Effort) == true ? row.Effort : "";
            row.Picker = new ModelPicker(project, model?.Id ?? "", effort);
            row.Picker.Populate(models);
            row.Prerequisites = string.Join(", ", row.DependsOn);
        }
        return rows;
    }

    internal WorkItem Build(ProjectId project, List<WorkItem> earlier)
    {
        if (!Enum.TryParse<Priority>(Priority, true, out var priority) || !Enum.IsDefined(priority))
            throw new ArgumentException($"Choose Low, Normal, High or Urgent for task {Number}.");
        var ids = new List<WorkItemId>();
        foreach (var value in Prerequisites.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(value, out var index) || index < 1 || index > earlier.Count)
                throw new ArgumentException($"Task {Number} can only depend on earlier tasks.");
            ids.Add(earlier[index - 1].Id);
        }
        return new WorkItem(project, Title).Edit(Title, Description, priority,
            Picker.Model.Value, Picker.Effort.Value).WithDependencies(ids).Plan(Roadmap);
    }

    public ModelPicker Picker { get; private set; } = null!;
    public Choice[] Priorities { get; } = Enum.GetNames<Priority>().Select(p => new Choice(p, p)).ToArray();
    public int Number { get; private set; }
    public string Roadmap { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Priority { get; set; } = "Normal";
    public string Model { get; set; } = "";
    public string Effort { get; set; } = "";
    public int[] DependsOn { get; set; } = [];
    public string Prerequisites { get; set; } = "";
}
