using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Coordinates selection, editor drafts and live board updates on the dispatcher.
/// </summary>
public sealed partial class BoardViewModel : ObservableObject, IBoardScreen
{
    /// <summary>
    /// Loads the first repository and starts observing changes.
    /// </summary>
    /// <param name="board">
    /// Shared scheduler and board.
    /// </param>
    /// <param name="desktop">
    /// Native interactions for this workspace.
    /// </param>
    /// <param name="catalog">
    /// Locally available execution choices.
    /// </param>
    public BoardViewModel(IBoard board, IDesktopActions desktop, IModelCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(desktop);
        _board = board;
        ArgumentNullException.ThrowIfNull(catalog);
        _catalog = catalog;
        _desktop = desktop;
        Projects = board.Projects();
        if (Projects.Count > 0) Choose(Projects[0]);
        else Refresh();
    }

    /// <inheritdoc/>
    public void RefreshIfChanged()
    {
        if (_revision != _board.Revision) Guard(Refresh);
        else if (Active) UpdateActivity();
    }

    /// <inheritdoc/>
    public void OpenAlert(TaskAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        if (Editing) return;
        var project = Projects.FirstOrDefault(p => p.Id == alert.Project.Id);
        if (project == null) return;
        var item = _board.Tasks(project.Id).FirstOrDefault(t => t.Id == alert.Item.Id);
        if (item == null) return;
        Choose(project);
        Select(item);
    }

    private void RefreshAlerts()
    {
        var current = Projects.SelectMany(p => _board.Tasks(p.Id)
            .Where(t => t.Stage is Stage.Blocked or Stage.Review)
            .Select(t => new TaskAlert(p, t))).ToDictionary(a => a.Item.Id);
        _unread.RemoveWhere(id => !current.ContainsKey(id));
        foreach (var (id, alert) in current)
        {
            if (_alerts.TryGetValue(id, out var previous) && ReferenceEquals(previous.Item, alert.Item)) continue;
            if (!_initialized && !alert.Item.AwaitingInput) continue;
            _unread.Add(id);
            if (_initialized) Attention?.Invoke(alert);
        }
        _initialized = true;
        _alerts = current;
        var links = Projects.Select(p => new ProjectLink(p, p.Id == Project?.Id,
            current.Values.Count(a => a.Project.Id == p.Id && _unread.Contains(a.Item.Id)))).ToArray();
        if (!Sidebar.SequenceEqual(links)) Sidebar = links;
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception error) { _desktop.ReportError(error.GetBaseException().Message); }
    }

    private void Refresh()
    {
        _revision = _board.Revision;
        RefreshAlerts();
        var tasks = Project == null ? [] : _board.Tasks(Project.Id);
        var selected = tasks.FirstOrDefault(t => t.Id == _selection);
        if (!ReferenceEquals(selected, Selected)) Answer = "";
        Selected = selected;
        if (selected != null && Project != null)
        {
            var model = Default(selected.Model, Project.Model, "Codex default");
            var effort = Default(selected.Effort, Project.Effort, "default effort");
            Execution = $"{model}   /   {effort}   /   {selected.Priority} priority";
            if (selected.FullAccess) Execution += "   /   Full access";
        }
        if (!tasks.SequenceEqual(_previous) || _shown != _selection || Lanes.Length == 0)
        {
            _previous = tasks;
            _shown = _selection;
            Lanes = Enum.GetValues<Stage>().Select(stage => new Lane(
                _names[(int)stage], _colors[(int)stage], tasks.Where(t => t.Stage == stage)
                    .Select(t => new Card(t, t.Id == _selection)).ToArray())).ToArray();
        }
        History = _transcript.Read(_board, selected?.Id);
        HasProject = Project != null;
        Welcome = !HasProject;
        HasTask = selected != null;
        Queued = selected?.Stage == Stage.Todo;
        Asking = selected?.Block == Block.Question;
        Approval = selected?.Block == Block.Approval;
        Blocked = selected?.Stage == Stage.Blocked;
        Active = Asking || Approval || selected?.Stage == Stage.InProgress;
        Editable = selected?.CanRun == true;
        Deletable = HasTask && !Active;
        Retryable = Blocked && !Active;
        Review = selected?.Stage == Stage.Review;
        Accepted = selected?.Stage == Stage.Done;
        CanContinue = Review && selected?.ThreadId != null;
        if (_feedbackTask != selected?.Id)
        {
            _feedbackTask = selected?.Id;
            Feedback = "";
        }
        UpdateActivity();
        Running = _board.Running;
        ProjectAction = Project?.QueuePaused == true ? "Resume project" : "Pause project";
        QueueStatus = Project?.QueuePaused == true ? "Project paused" :
            Project?.WaitForReview == true && tasks.Any(t => t.Stage == Stage.Review) ? "Waiting for review" : "";
        Summary = $"{tasks.Count} tasks   /   {tasks.Count(t => t.Stage == Stage.Todo)} queued";
    }

    private void UpdateActivity()
    {
        if (Selected?.StartedAt is not { } start)
        {
            Activity = "";
            return;
        }
        var now = DateTime.UtcNow;
        var duration = (Selected.CompletedAt ?? now) - start;
        var elapsed = $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}";
        var state = Selected.AwaitingInput ? "Waiting for you" : _transcript.Activity;
        if (Selected.Stage == Stage.InProgress && now - (_transcript.LastActivity ?? start) >= _quietThreshold)
            state = "No output for 5+ min";
        Activity = Active ? $"{state}   {elapsed}" : elapsed;
    }

    [RelayCommand]
    private void ToggleProject() => Guard(() =>
    {
        if (Project == null) return;
        var changed = Project with { QueuePaused = !Project.QueuePaused };
        _board.Save(changed);
        Projects = _board.Projects();
        Project = changed;
        Refresh();
    });

    private static string Default(string value, string inherited, string fallback) =>
        !string.IsNullOrWhiteSpace(value) ? value : string.IsNullOrWhiteSpace(inherited) ? fallback : inherited;

    [RelayCommand]
    private void Choose(Project project)
    {
        Project = project;
        _selection = null;
        Refresh();
    }

    [RelayCommand]
    private void Select(WorkItem? task)
    {
        if (task != null) _unread.Remove(task.Id);
        _selection = task?.Id;
        Refresh();
    }

    [RelayCommand]
    private void Toggle() => Guard(() => { _board.Schedule(!_board.Running); Refresh(); });

    private void Apply(Action<WorkItem> action) => Guard(() =>
    {
        if (Selected == null) return;
        action(Selected);
        Refresh();
    });

    [RelayCommand]
    private void Up() => Apply(item => _board.Move(item.Id, true));

    [RelayCommand]
    private void Down() => Apply(item => _board.Move(item.Id, false));

    [RelayCommand]
    private void Run() => Apply(item => _board.Start(item.Id));

    [RelayCommand]
    private void Fresh() => Apply(item => _board.Start(item.Id, fresh: true));

    [RelayCommand]
    private void Stop() => Apply(item => _board.Stop(item.Id));

    [RelayCommand]
    private void Send() => Apply(item => _board.Respond(item, HumanReply.Answer(Answer)));

    [RelayCommand]
    private void Approve() => Apply(item => _board.Respond(item, HumanReply.Decide(true)));

    [RelayCommand]
    private void Decline() => Apply(item => _board.Respond(item, HumanReply.Decide(false)));

    [RelayCommand]
    private void Reopen() => Apply(item => _board.Reopen(item.Id));

    [RelayCommand]
    private void RequestChanges() => Apply(item =>
    {
        _board.RequestChanges(item, Feedback);
        Feedback = "";
    });

    [RelayCommand]
    private void Done() => Apply(item => _board.Accept(item.Id));

    [RelayCommand]
    private void Delete() => Apply(item =>
    {
        if (!_desktop.ConfirmDeletion(item.Title)) return;
        _board.Delete(item.Id);
        _selection = null;
    });

    [RelayCommand]
    private void Edit(string mode)
    {
        Editor = new BoardEditor(mode, Project, Selected);
        Editor.Picker.Populate(_models);
        Editing = true;
        if (_models.Count == 0 && !RefreshModelsCommand.IsRunning)
            _ = RefreshModelsCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private async Task RefreshModelsAsync(CancellationToken token)
    {
        ModelError = "";
        ModelStatus = "Loading models from Codex…";
        try
        {
            _models = await _catalog.ListAsync(token);
            Editor.Picker.Populate(_models);
            ModelStatus = "Available through your Codex login";
        }
        catch (Exception error)
        {
            ModelStatus = "Could not load models. Check Codex and retry.";
            ModelError = error.GetBaseException().Message;
        }
    }

    [RelayCommand]
    private void AttachFiles()
    {
        Editor.Error = "";
        try
        {
            foreach (var path in _desktop.PickFiles())
            {
                if (Editor.Attachments.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (Editor.Attachments.Count >= TaskAttachment.MAX_COUNT)
                    throw new ArgumentException($"Attach up to {TaskAttachment.MAX_COUNT} files.");
                if (new FileInfo(path).Length > TaskAttachment.MAX_BYTES)
                    throw new ArgumentException("Choose files up to 4 MiB each.");
                Editor.Attachments.Add(TaskAttachment.Create(path, File.ReadAllBytes(path)));
            }
        }
        catch (Exception error) { Editor.Error = error.GetBaseException().Message; }
    }

    [RelayCommand]
    private void RemoveFile(TaskAttachment file) => Editor.Attachments.Remove(file);

    [RelayCommand]
    private void Browse()
    {
        if (_desktop.PickRepository() is not { } path) return;
        Editor.Path = path;
        if (string.IsNullOrWhiteSpace(Editor.Title)) Editor.Title = Path.GetFileName(path);
    }

    [RelayCommand]
    private void Cancel() => Editing = false;

    [RelayCommand]
    private void Save()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(Editor.Title))
                throw new ArgumentException($"{Editor.Label} is required.");
            if (Editor.EditingProject)
            {
                var project = Editor.ProjectDraft();
                _board.Save(project);
                Projects = _board.Projects();
                Choose(Projects.Single(p => p.Id == project.Id));
            }
            else
            {
                var item = Editor.TaskDraft(Project!.Id);
                _board.Save(item);
                Select(item);
            }
            Editing = false;
        }
        catch (Exception e) { Editor.Error = e.GetBaseException().Message; }
    }

    [ObservableProperty] public partial BoardEditor Editor { get; set; } = new("Add", null, null);
    private IReadOnlyList<Project> Projects { get; set; }
    [ObservableProperty] public partial ProjectLink[] Sidebar { get; set; } = [];
    [ObservableProperty] public partial string Activity { get; set; } = "";
    [ObservableProperty] public partial string ProjectAction { get; set; } = "";
    [ObservableProperty] public partial string QueueStatus { get; set; } = "";
    [ObservableProperty] public partial string Execution { get; set; } = "";
    [ObservableProperty] public partial Project? Project { get; set; }
    [ObservableProperty] public partial WorkItem? Selected { get; set; }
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
    public IEnumerable<Entry> Conversation => _transcript.Conversation;
    [ObservableProperty] public partial bool CanContinue { get; set; }
    [ObservableProperty] public partial bool Accepted { get; set; }
    [ObservableProperty] public partial string Feedback { get; set; } = "";
    [ObservableProperty] public partial bool Review { get; set; }
    [ObservableProperty] public partial bool Running { get; set; }
    [ObservableProperty] public partial bool Editing { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string History { get; set; } = "";
    [ObservableProperty] public partial string Answer { get; set; } = "";
    [ObservableProperty] public partial string ModelStatus { get; set; } = "";
    [ObservableProperty] public partial string ModelError { get; set; } = "";

    public event Action<TaskAlert>? Attention;

    private Dictionary<WorkItemId, TaskAlert> _alerts = [];
    private readonly HashSet<WorkItemId> _unread = [];
    private bool _initialized;
    private static readonly TimeSpan _quietThreshold = TimeSpan.FromMinutes(5);
    private static readonly string[] _names = ["TODO", "In Progress", "Blocked", "Review", "Done"];
    private static readonly string[] _colors = ["#9DAEC7", "#42DCE7", "#FBAB76", "#BEA4FF", "#61DDB0"];
    private readonly IModelCatalog _catalog;
    private IReadOnlyList<AgentModel> _models = [];
    private readonly IBoard _board;
    private readonly IDesktopActions _desktop;
    private readonly Transcript _transcript = new();
    private IReadOnlyList<WorkItem> _previous = [];
    private WorkItemId? _selection;
    private WorkItemId? _feedbackTask;
    private WorkItemId? _shown;
    private long _revision;
}
