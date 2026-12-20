using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Isolated editable draft. Saving validates values before changing the board.
/// </summary>
public sealed partial class BoardEditor : ObservableObject
{
    internal BoardEditor(string mode, Project? project, WorkItem? selected)
    {
        EditingProject = mode is "Add" or "Settings";
        EditingTask = !EditingProject;
        draftProject = mode == "Settings" ? project : null;
        draftTask = mode == "Edit" ? selected : null;
        Heading = mode switch
        {
            "Settings" => "Project settings", "Add" => "Add project",
            "Edit" => "Edit task", _ => "New task"
        };
        Label = EditingProject ? "Project name" : "Task title";
        Title = draftProject?.Name ?? draftTask?.Title ?? "";
        Description = draftTask?.Description ?? "";
        Path = draftProject?.Path.Value ?? "";
        Limit = (draftProject?.MaxConcurrency ?? 1).ToString();
        Model = draftProject?.Model ?? draftTask?.Model ?? "";
        Effort = draftProject?.Effort ?? draftTask?.Effort ?? "";
        Instructions = draftProject?.Instructions ?? draftTask?.Instructions ?? "";
        Priority = draftTask?.Priority ?? Priority.Normal;
    }

    internal Project ProjectDraft()
    {
        if (!int.TryParse(Limit, out var max)) throw new ArgumentException("Enter a numeric limit.");
        var root = new RepositoryPath(Path);
        return (draftProject ?? new Project(Title, root)) with
        {
            Name = Title, Path = root, MaxConcurrency = max, Model = Model.Trim(),
            Effort = Effort.Trim(), Instructions = Instructions
        };
    }

    internal WorkItem TaskDraft(ProjectId project) =>
        (draftTask ?? new WorkItem(project, Title)).Edit(Title, Description, Priority, Model, Effort, Instructions);

    public bool EditingProject { get; }
    public bool EditingTask { get; }
    [ObservableProperty] public partial Priority Priority { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Path { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty] public partial string Model { get; set; } = "";
    [ObservableProperty] public partial string Effort { get; set; } = "";
    [ObservableProperty] public partial string Instructions { get; set; } = "";
    [ObservableProperty] public partial string Heading { get; set; } = "";
    [ObservableProperty] public partial string Label { get; set; } = "";
    [ObservableProperty] public partial string Limit { get; set; } = "";
    [ObservableProperty] public partial string Error { get; set; } = "";
    public Priority[] Priorities { get; } = Enum.GetValues<Priority>();

    private readonly Project? draftProject;
    private readonly WorkItem? draftTask;
}
