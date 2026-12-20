using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;
using Selkie.Models.Ideas;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Edits one suggestion while keeping model and workflow choices restricted to known local settings.
/// </summary>
public sealed partial class IdeaPlanRow : ObservableObject
{
    internal IdeaPlanRow(IdeaTask task, Project project, IReadOnlyList<AgentModel> models,
        WorkflowChoice[] choices, bool suggested)
    {
        Title = task.Title;
        Description = task.Description;
        Criteria = task.Criteria;
        Instructions = task.Instructions;
        Priority = task.Priority;
        Prerequisites = task.Prerequisites;
        var model = models.FirstOrDefault(m => m.Id == task.Model);
        var effort = model?.Efforts.Contains(task.Effort) == true ? task.Effort : "";
        Picker = new ModelPicker(project, suggested ? model?.Id ?? "" : task.Model, suggested ? effort : task.Effort);
        Picker.Populate(models);
        Choice = choices.FirstOrDefault(c => c.Plan == task.Workflow) ??
            new WorkflowChoice($"{task.Workflow?.Name} (saved)", task.Workflow);
        Workflows = choices.Contains(Choice) ? choices : [.. choices, Choice];
    }

    internal IdeaTask Snapshot() => new()
    {
        Title = Title.Trim(), Description = Description, Criteria = Criteria, Instructions = Instructions,
        Priority = Priority, Prerequisites = Prerequisites, Workflow = Choice.Plan,
        Model = Picker.Model.Value, Effort = Picker.Effort.Value
    };

    [ObservableProperty] public partial int Number { get; set; }
    [ObservableProperty] public partial string Prerequisites { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public string Criteria { get; set; }
    public string Instructions { get; set; }
    public Priority Priority { get; set; }
    public Choice[] Priorities { get; } = Enum.GetNames<Priority>().Select(p => new Choice(p, p)).ToArray();
    public string PriorityName
    {
        get => Priority.ToString();
        set
        {
            if (Enum.TryParse<Priority>(value, out var selected)) Priority = selected;
        }
    }
    public WorkflowChoice Choice { get; set; }
    public WorkflowChoice[] Workflows { get; }
    public ModelPicker Picker { get; }
}
