using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.App.ViewModels;

/// <summary>Presentation of one task in its board lane.</summary>
/// <param name="Task">Durable task snapshot.</param>
/// <param name="Selected">Whether the details pane shows this card.</param>
public sealed record Card(WorkItem Task, bool Selected)
{
    public string Status => Task.Stage switch
    {
        Stage.Todo => "Queued",
        Stage.InProgress => "Running",
        Stage.Blocked => Task.Block.ToString(),
        Stage.Review => "Ready",
        _ => "Accepted"
    };
}

/// <summary>Named board column with ordered cards.</summary>
/// <param name="Name">Column heading.</param>
/// <param name="Color">Column accent brush.</param>
/// <param name="Cards">Tasks visible in this column.</param>
public sealed record Lane(string Name, string Color, Card[] Cards);

/// <summary>Repository link with selection state for the sidebar.</summary>
/// <param name="Project">Registered repository.</param>
/// <param name="Selected">Whether its board is visible.</param>
public sealed record ProjectLink(Project Project, bool Selected);

/// <summary>Coordinates selection, editor drafts and live board updates on the dispatcher.</summary>
public sealed partial class BoardViewModel : ObservableObject, IDisposable
{
    /// <summary>Loads the first repository and starts observing changes.</summary>
    /// <param name="board">Shared scheduler and board.</param>
    public BoardViewModel(Board board)
    {
        this.board = board;
        Projects = board.Projects();
        if (Projects.Length > 0) Choose(Projects[0]);
        else Refresh();
        timer.Tick += Tick;
        timer.Start();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        timer.Stop();
        timer.Tick -= Tick;
    }

    private void Tick(object? sender, EventArgs e)
    {
        if (revision != board.Revision) Guard(Refresh);
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception error) { MessageBox.Show(error.GetBaseException().Message, "Selkie"); }
    }

    private void Refresh()
    {
        revision = board.Revision;
        var tasks = Project == null ? [] : board.Tasks(Project.Id);
        var selected = tasks.FirstOrDefault(t => t.Id == selection);
        if (!ReferenceEquals(selected, Selected)) Answer = "";
        Selected = selected;
        if (selected != null && Project != null)
        {
            var model = Default(selected.Model, Project.Model, "Codex default");
            var effort = Default(selected.Effort, Project.Effort, "default effort");
            Execution = $"{model}   /   {effort}   /   {selected.Priority} priority";
        }
        if (!tasks.SequenceEqual(previous) || shown != selection || Lanes.Length == 0)
        {
            previous = tasks;
            shown = selection;
            Lanes = Enum.GetValues<Stage>().Select(stage => new Lane(
                Names[(int)stage], Colors[(int)stage], tasks.Where(t => t.Stage == stage)
                    .Select(t => new Card(t, t.Id == selection)).ToArray())).ToArray();
        }
        History = selected == null ? "" : Transcript(board.History(selected.Id));
        HasProject = Project != null;
        Welcome = !HasProject;
        HasTask = selected != null;
        Queued = selected?.Stage == Stage.Todo;
        Asking = selected?.Block == Block.Question;
        Approval = selected?.Block == Block.Approval;
        Blocked = selected?.Stage == Stage.Blocked;
        Active = Asking || Approval || selected?.Stage == Stage.InProgress;
        Editable = !Active && (Queued || Blocked);
        Deletable = HasTask && !Active;
        Retryable = Blocked && !Active;
        Review = selected?.Stage == Stage.Review;
        Running = board.Running;
        Summary = $"{tasks.Length} tasks   /   {tasks.Count(t => t.Stage == Stage.Todo)} queued";
    }

    private static string Default(string value, string inherited, string fallback) =>
        !string.IsNullOrWhiteSpace(value) ? value : string.IsNullOrWhiteSpace(inherited) ? fallback : inherited;

    private static string Transcript(Entry[] history)
    {
        var text = new StringBuilder();
        var pending = new StringBuilder();
        foreach (var e in history)
        {
            if (e.Source is "Text" or "Output")
            {
                pending.Append(e.Text);
                continue;
            }
            if (e.Source is "Agent" or "Command") pending.Clear();
            if (e.Source == "Board" && e.Text == "Started") text.AppendLine($"── Attempt {e.Attempt} ──");
            text.AppendLine($"{e.At:HH:mm:ss}  {e.Source}   {e.Text}");
        }
        return text.Append(pending).ToString();
    }

    [RelayCommand]
    private void Choose(Project project)
    {
        Project = project;
        Sidebar = Projects.Select(p => new ProjectLink(p, p.Id == project.Id)).ToArray();
        selection = null;
        Refresh();
    }

    [RelayCommand]
    private void Select(WorkItem? task)
    {
        selection = task?.Id;
        Refresh();
    }

    [RelayCommand]
    private void Toggle() => Guard(() => { board.Schedule(!board.Running); Refresh(); });

    [RelayCommand]
    private void Act(string action) => Guard(() =>
    {
        if (Selected is not { } item) return;
        switch (action)
        {
            case "Up": board.Move(item.Id, true); break;
            case "Down": board.Move(item.Id, false); break;
            case "Run": board.Start(item.Id); break;
            case "Fresh": board.Start(item.Id, fresh: true); break;
            case "Stop": board.Stop(item.Id); break;
            case "Send": board.Respond(item, Answer); break;
            case Board.Approve:
            case Board.Decline: board.Respond(item, action); break;
            case "Done": board.Accept(item.Id); break;
            case "Delete":
                if (MessageBox.Show($"Delete “{item.Title}” and its history?", "Delete task",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    board.Delete(item.Id);
                    selection = null;
                }
                break;
        }
        Refresh();
    });

    [RelayCommand]
    private void Edit(string mode)
    {
        EditingProject = mode is "Add" or "Settings";
        EditingTask = !EditingProject;
        draftProject = mode == "Settings" ? Project : null;
        draftTask = mode == "Edit" ? Selected : null;
        Heading = mode switch
        {
            "Settings" => "Project settings", "Add" => "Add project",
            "Edit" => "Edit task", _ => "New task"
        };
        Label = EditingProject ? "Project name" : "Task title";
        Title = draftProject?.Name ?? draftTask?.Title ?? "";
        Description = draftTask?.Description ?? "";
        Path = draftProject?.Path ?? "";
        Limit = (draftProject?.MaxConcurrency ?? 1).ToString();
        Model = draftProject?.Model ?? draftTask?.Model ?? "";
        Effort = draftProject?.Effort ?? draftTask?.Effort ?? "";
        Instructions = draftProject?.Instructions ?? draftTask?.Instructions ?? "";
        Priority = draftTask?.Priority ?? Priority.Normal;
        Error = "";
        Editing = true;
    }

    [RelayCommand]
    private void Browse()
    {
        var dialog = new OpenFolderDialog { Title = "Select repository root" };
        if (dialog.ShowDialog() != true) return;
        Path = dialog.FolderName;
        if (string.IsNullOrWhiteSpace(Title)) Title = new DirectoryInfo(Path).Name;
    }

    [RelayCommand]
    private void Cancel() => Editing = false;

    [RelayCommand]
    private void Save()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(Title)) throw new ArgumentException($"{Label} is required.");
            if (EditingProject)
            {
                if (!int.TryParse(Limit, out var max)) throw new ArgumentException("Enter a numeric limit.");
                var project = (draftProject ?? new Project { Name = Title, Path = Path }) with
                {
                    Name = Title, Path = Path.Trim(), MaxConcurrency = max, Model = Model,
                    Effort = Effort, Instructions = Instructions
                };
                board.Save(project);
                Projects = board.Projects();
                Choose(Projects.Single(p => p.Id == project.Id));
            }
            else
            {
                var item = (draftTask ?? new WorkItem { ProjectId = Project!.Id, Title = Title }) with
                {
                    Title = Title, Description = Description, Model = Model, Effort = Effort,
                    Instructions = Instructions, Priority = Priority
                };
                board.Save(item);
                Select(item);
            }
            Editing = false;
        }
        catch (Exception e) { Error = e.GetBaseException().Message; }
    }

    private Project[] Projects { get; set; }
    [ObservableProperty] public partial ProjectLink[] Sidebar { get; set; } = [];
    [ObservableProperty] public partial string Execution { get; set; } = "";
    [ObservableProperty] public partial Project? Project { get; set; }
    [ObservableProperty] public partial WorkItem? Selected { get; set; }
    [ObservableProperty] public partial Priority Priority { get; set; }
    [ObservableProperty] public partial Lane[] Lanes { get; set; } = [];
    [ObservableProperty] public partial bool HasProject { get; set; }
    [ObservableProperty] public partial bool Welcome { get; set; }
    [ObservableProperty] public partial bool HasTask { get; set; }
    [ObservableProperty] public partial bool Queued { get; set; }
    [ObservableProperty] public partial bool Asking { get; set; }
    [ObservableProperty] public partial bool Approval { get; set; }
    [ObservableProperty] public partial bool Blocked { get; set; }
    [ObservableProperty] public partial bool Active { get; set; }
    [ObservableProperty] public partial bool Editable { get; set; }
    [ObservableProperty] public partial bool Deletable { get; set; }
    [ObservableProperty] public partial bool Retryable { get; set; }
    [ObservableProperty] public partial bool Review { get; set; }
    [ObservableProperty] public partial bool Running { get; set; }
    [ObservableProperty] public partial bool Editing { get; set; }
    [ObservableProperty] public partial bool EditingProject { get; set; }
    [ObservableProperty] public partial bool EditingTask { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string History { get; set; } = "";
    [ObservableProperty] public partial string Answer { get; set; } = "";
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

    private static readonly string[] Names = ["TODO", "In Progress", "Blocked", "Review", "Done"];
    private static readonly string[] Colors = ["#9DAEC7", "#42DCE7", "#FBAB76", "#BEA4FF", "#61DDB0"];
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(350);
    private readonly DispatcherTimer timer = new() { Interval = RefreshInterval };
    private readonly Board board;
    private Project? draftProject;
    private WorkItem? draftTask;
    private WorkItem[] previous = [];
    private Guid? selection;
    private Guid? shown;
    private long revision;
}
