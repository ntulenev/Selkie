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
        _draftProject = mode == "Settings" ? project : null;
        _draftTask = mode == "Edit" ? selected : null;
        Heading = mode switch
        {
            "Settings" => "Project settings", "Add" => "Add project",
            "Edit" => "Edit task", _ => "New task"
        };
        Label = EditingProject ? "Project name" : "Task title";
        Title = _draftProject?.Name ?? _draftTask?.Title ?? "";
        Description = _draftTask?.Description ?? "";
        Path = _draftProject?.Path.Value ?? "";
        Limit = (_draftProject?.MaxConcurrency ?? 1).ToString();
        Picker = new ModelPicker(EditingTask ? project : null, _draftProject?.Model ?? _draftTask?.Model ?? "",
            _draftProject?.Effort ?? _draftTask?.Effort ?? "");
        Instructions = _draftProject?.Instructions ?? _draftTask?.Instructions ?? "";
        Priority = _draftTask?.Priority ?? Priority.Normal;
        FullAccess = _draftTask?.FullAccess ?? false;
        if (_draftTask != null)
            foreach (var file in _draftTask.Attachments) Attachments.Add(file);
        WaitForReview = _draftProject?.WaitForReview ?? false;
    }

    internal Project ProjectDraft()
    {
        if (!int.TryParse(Limit, out var max)) throw new ArgumentException("Enter a numeric limit.");
        var root = new RepositoryPath(Path);
        return (_draftProject ?? new Project(Title, root)) with
        {
            Name = Title, Path = root, MaxConcurrency = max, Model = Picker.Model.Value,
            Effort = Picker.Effort.Value, Instructions = Instructions, WaitForReview = WaitForReview
        };
    }

    internal WorkItem TaskDraft(ProjectId project) =>
        (_draftTask ?? new WorkItem(project, Title)).Edit(Title, Description, Priority,
            Picker.Model.Value, Picker.Effort.Value, Instructions)
            .WithFullAccess(FullAccess).WithAttachments(Attachments);

    public System.Collections.ObjectModel.ObservableCollection<TaskAttachment> Attachments { get; } = [];

    [ObservableProperty] public partial bool WaitForReview { get; set; }
    public bool WasPrivileged => _draftTask is { FullAccess: true, ThreadId: not null };
    [ObservableProperty] public partial bool FullAccess { get; set; }
    public bool EditingProject { get; }
    public bool EditingTask { get; }
    [ObservableProperty] public partial Priority Priority { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Path { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    public ModelPicker Picker { get; }
    [ObservableProperty] public partial string Instructions { get; set; } = "";
    [ObservableProperty] public partial string Heading { get; set; } = "";
    [ObservableProperty] public partial string Label { get; set; } = "";
    [ObservableProperty] public partial string Limit { get; set; } = "";
    [ObservableProperty] public partial string Error { get; set; } = "";
    public Priority[] Priorities { get; } = Enum.GetValues<Priority>();

    private readonly Project? _draftProject;
    private readonly WorkItem? _draftTask;
}
