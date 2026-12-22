using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Coordinates selection, editor drafts and live board updates on the dispatcher.
/// </summary>
public sealed partial class BoardViewModel : ObservableObject, IBoardScreen, ITaskInteraction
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
    /// <param name="library">
    /// Local drafts, preferences and reusable prompts.
    /// </param>
    /// <param name="worker">
    /// Dispatches database operations without blocking the desktop.
    /// </param>
    public BoardViewModel(IBoard board, IDesktopActions desktop, IModelCatalog catalog, IWorkspaceLibrary library,
        IBoardWorker worker)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(desktop);
        ArgumentNullException.ThrowIfNull(worker);
        _worker = worker;
        _board = board;
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(library);
        _library = library;
        _catalog = catalog;
        _desktop = desktop;
        _commands = new TaskCommands(board, desktop, library, this);
        _projectEditor = new ProjectEditorSession(board, worker, library,
            (project, id) => new IdeaEditor(board, worker, desktop, catalog, library, project, _models, id));
        _autosave = new DraftAutosave(PersistDraftsAsync, error => DraftSaveError = error);
        _reviews = new ReviewDraftSession(library, _autosave);
        _reviews.Reconcile(board.Snapshot());
        _drafts = new TaskDraftSession(board, library, CollectScreenshots);
        Search = new BoardSearch(board, worker, desktop);
        board.Machine(library.Data.Machine, "");
        Projects = board.Projects();
        Project = Projects.FirstOrDefault(p => p.Id == library.Data.LastProject);
        RestoreSelection();
        CollectScreenshots();
        Refresh();
    }

    /// <summary>
    /// Shows the context that would accompany the selected task from the project checkout.
    /// </summary>
    /// <param name="project">
    /// Current project.
    /// </param>
    /// <param name="token">
    /// Window cancellation.
    /// </param>
    public Task<string> PreviewContextAsync(Project project, CancellationToken token)
    {
        var goal = Selected is { } item ? item.Title + " " + item.Description : "";
        return _board.PreviewContextAsync(project.Id, goal, token);
    }

    /// <inheritdoc/>
    public void RefreshIfChanged()
    {
        if (!Available) return;
        _ = _autosave.TickAsync();
        if (Editing && Editor.EditingTask) _ = _drafts.SaveAsync();
        if (_revision != _board.Revision) Guard(Refresh);
        else
        {
            if (Active) UpdateActivity();
            ExplainQueue();
        }
    }

    /// <inheritdoc/>
    public void OpenAlert(TaskAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        if (!Available || Editing || Planning) return;
        var project = Projects.FirstOrDefault(p => p.Id == alert.Project.Id);
        if (project == null) return;
        var item = _board.Tasks(project.Id).FirstOrDefault(t => t.Id == alert.Item.Id);
        if (item == null) return;
        if (IsArchived(item)) ShowArchived = true;
        Choose(project);
        Select(item);
    }

    private void ExplainQueue()
    {
        if (Project == null || Lanes.Length == 0 || Lanes[(int)Stage.Todo].Cards.Count == 0)
        {
            QueueExplanation = "";
            _dispatch = null;
            return;
        }
        if (_board.ReadDispatchStatus(Project.Id) is not { } status)
        {
            QueueExplanation = Queued ? _lanes.SelectedHold : "";
            return;
        }
        if (_dispatch != status || _queueProject != Project.Id || _queueRevision != _stateRevision)
        {
            _dispatch = status;
            _queueProject = Project.Id;
            _queueRevision = _stateRevision;
            _lanes.Explain(Project, _board.Tasks(Project.Id), status);
        }
        QueueExplanation = Queued ? _lanes.SelectedHold : "";
    }

    private void RefreshAlerts()
    {
        if (_stateRevision != _board.StateRevision)
        {
            _stateRevision = _board.StateRevision;
            Projects = _board.Projects();
            Project = Projects.FirstOrDefault(p => p.Id == Project?.Id);
            var owners = Projects.ToDictionary(p => p.Id);
            var items = _board.Snapshot().Where(t => owners.ContainsKey(t.ProjectId)).ToArray();
            Dashboard.Update(Projects, items);
            BoardChanged?.Invoke(Projects, items);
            _inbox.Update(owners, items, alert => Attention?.Invoke(alert), RespondInline);
        }
        var links = _inbox.Links(Projects, Project?.Id);
        if (!Sidebar.SequenceEqual(links)) Sidebar = links;
    }

    private void RespondInline(WorkItem prompt, Func<HumanReply> reply)
    {
        Guard(() =>
        {
            if (!Requests.Any(r => ReferenceEquals(r.Alert.Item, prompt)))
                throw new InvalidOperationException("This request has expired.");
            var answer = reply();
            _ = ChangeAsync(() => _board.Respond(prompt, answer));
        });
    }

    private async Task WriteAsync(Action change)
    {
        if (!Available) throw new InvalidOperationException("Wait for the previous operation to complete.");
        Available = false;
        try
        {
            await _worker.RunAsync(() =>
            {
                change();
                return true;
            });
        }
        finally { Available = true; }
    }

    private async Task ChangeAsync(Action change, Action? after = null)
    {
        try
        {
            await WriteAsync(change);
            after?.Invoke();
            Refresh();
        }
        catch (Exception error) { _desktop.ReportError(error.GetBaseException().Message); }
    }

    /// <summary>
    /// Creates a local memory draft with the selected task as the initial preview goal.
    /// </summary>
    public MemoryEditor EditMemory() => new(_board, _worker, _library,
        Project ?? throw new InvalidOperationException("Select a project first."),
        Selected == null ? "" : Selected.Title + " " + Selected.Description);

    /// <summary>
    /// Opens a project-specific planning session without switching the board selection.
    /// </summary>
    public IdeaEditor EditIdeas() => new(_board, _worker, _desktop, _catalog, _library,
        Project ?? throw new InvalidOperationException("Select a project first."), _models);

    /// <summary>
    /// Reconciles scheduler changes and optionally navigates to a linked card.
    /// </summary>
    /// <param name="linked">
    /// Card selected in the idea window, if any.
    /// </param>
    public void ReturnFromIdeas(WorkItem? linked)
    {
        CollectScreenshots();
        Projects = _board.Projects();
        Project = Projects.First(p => p.Id == Project!.Id);
        if (linked != null && linked.ProjectId == Project.Id) Select(linked);
        else Refresh();
    }

    /// <summary>
    /// Saves the current pane sizes and sidebar preference.
    /// </summary>
    public void SaveLayout() => _library.RequestSave();

    /// <summary>
    /// Waits for confirmed settings to reach disk and propagates save failures to the caller.
    /// </summary>
    public Task SaveLayoutAsync() => _library.SaveAsync();

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception error) { _desktop.ReportError(error.GetBaseException().Message); }
    }

    private void Refresh()
    {
        _revision = _board.Revision;
        OnPropertyChanged(nameof(Today));
        RefreshAlerts();
        var tasks = Project == null ? [] : _board.Tasks(Project.Id)
            .Where(t => ShowArchived || !IsArchived(t)).ToArray();
        var selected = tasks.FirstOrDefault(t => t.Id == _selection);
        if (!ReferenceEquals(selected, Selected))
        {
            Answer = "";
            Changes = null;
            GitStatus = "";
        }
        Selected = selected;
        Access = selected != null && Project != null ? new TaskAccess(selected, Project.Policy) : null;
        if (selected != null && Project != null)
        {
            var model = Default(selected.Model, Project.Model, "Codex default");
            var effort = Default(selected.Effort, Project.Effort, "default effort");
            if (selected.Workflow is { } plan)
            {
                if (plan.Developer.Model.Length != 0) model = plan.Developer.Model;
                if (plan.Developer.Effort.Length != 0) effort = plan.Developer.Effort;
                model = $"{plan.Name}   /   {model}";
            }
            Execution = $"{model}   /   {effort}   /   {selected.Priority} priority";
            if (Access is { Granted: true }) Execution += $"   /   {Access.Label}";
        }
        Lanes = _lanes.Update(Project, tasks, _selection);
        if (_logOwner != selected?.Id)
        {
            _logOwner = selected?.Id;
            _following = true;
            _request++;
            _reading = false;
            _pendingPage = false;
            SetPage(new HistoryPage([], false, false));
        }
        if (_following && _logOwner != null)
        {
            if (_reading) _pendingPage = true;
            else _ = ReadPageAsync(null, false);
        }
        HasProject = Project != null;
        Welcome = Projects.Count == 0;
        Overview = !Welcome && !HasProject;
        Connected = !Welcome;
        HasFlow = selected?.Workflow?.Graph != null;
        HasTask = selected != null;
        Queued = selected?.Stage == Stage.Todo;
        ExplainQueue();
        Prerequisites = selected == null || Project == null || selected.Dependencies.IsEmpty ? "" :
            "Requires " + string.Join(", ", _board.Tasks(Project.Id)
                .Where(t => selected.Dependencies.Contains(t.Id)).Select(t => $"{t.Title} ({t.Stage})"));
        NextRequest = _inbox.Next(selected?.Id);
        Asking = selected?.Block == Block.Question;
        Approval = selected?.Block == Block.Approval;
        Blocked = selected?.Stage == Stage.Blocked;
        Active = Asking || Approval || selected?.Stage == Stage.InProgress;
        Editable = selected?.CanRun == true;
        Deletable = HasTask && !Active;
        Retryable = Blocked && !Active;
        Review = selected?.Stage == Stage.Review;
        Accepted = selected?.Stage == Stage.Done;
        ArchiveAction = selected != null && IsArchived(selected) ? "Restore" : "Archive";
        CanContinue = Review;
        DisplayFeedback(selected);
        UpdateActivity();
        Limits = UsageViewModel.DescribeLimits(_board.Limits);
        Running = _board.Running;
        ProjectAction = Project?.QueuePaused == true ? "Resume project" : "Pause project";
        QueueStatus = _board.DispatchError.Length > 0 ? _board.DispatchError :
            Project?.QueuePaused == true ? "Project paused" :
            Running && _board.ActivePlan != null ? (MonitoredPlan == null ? "Other plan active" : "Plan active") :
            Project?.WaitForReview == true && tasks.Any(t => t.Stage == Stage.Review) ? "Waiting for review" : "";
        Summary = $"{tasks.Length} tasks   /   {tasks.Count(t => t.Stage == Stage.Todo)} queued";
        TaskSaveHint = Running && Project?.QueuePaused == false
            ? "Eligible tasks can start automatically when saved."
            : "Automatic starts are paused.";
    }

    private async Task ReadPageAsync(long? cursor, bool forward)
    {
        if (_logOwner is not { } id) return;
        var request = ++_request;
        _reading = true;
        try
        {
            var page = await _worker.RunAsync(() => _board.Page(id, cursor, forward));
            if (request != _request) return;
            if (page.Rows.Count == 0 && cursor != null)
            {
                await ReadPageAsync(null, false);
                return;
            }
            SetPage(page);
            UpdateActivity();
        }
        catch (Exception error)
        {
            if (request == _request) _desktop.ReportError(error.GetBaseException().Message);
        }
        finally
        {
            if (request == _request || _logOwner == null)
            {
                _reading = false;
                if (_pendingPage && _following && _logOwner != null)
                {
                    _pendingPage = false;
                    _ = ReadPageAsync(null, false);
                }
            }
        }
    }

    private void SetPage(HistoryPage page)
    {
        _page = page;
        _following = !page.Newer;
        LogSnapshot = _transcript.Read(page, _logOwner);
        HasOlder = page.Older;
        HasNewer = page.Newer;
        Paged = HasOlder || HasNewer;
        PageNote = Paged ? $"{(_following ? "Live" : "Paused")} · {page.Rows.Count} events · page totals" : "";
    }

    [RelayCommand]
    private Task PageLog(string direction)
    {
        var cursor = direction switch
        {
            "Older" => _page.Rows.FirstOrDefault()?.Id,
            "Newer" => _page.Rows.LastOrDefault()?.Id,
            _ => null
        };
        return ReadPageAsync(cursor, direction == "Newer");
    }

    public IReadOnlyDictionary<int, string> NodeStates => _page.NodeStates;
    [ObservableProperty] public partial bool Paged { get; set; }
    [ObservableProperty] public partial bool HasOlder { get; set; }
    [ObservableProperty] public partial bool HasNewer { get; set; }
    [ObservableProperty] public partial string PageNote { get; set; } = "";

    private bool IsArchived(WorkItem item) =>
        item.Stage == Stage.Done && _library.Data.Archived.Contains(item.Id);

    [RelayCommand]
    private void Archive() => Apply(item =>
    {
        if (item.Stage != Stage.Done) return;
        if (!_library.Data.Archived.Remove(item.Id)) _library.Data.Archived.Add(item.Id);
        _library.RequestSave();
        _selection = null;
    });

    [RelayCommand]
    private void NextAttention()
    {
        if (!Available || Editing || Planning || !CanLeaveQuestion) return;
        RefreshIfChanged();
        if (NextRequest is { } next && CanLeaveQuestion) OpenAlert(next.Alert);
    }

    partial void OnAnswerChanged(string value) => OnPropertyChanged(nameof(CanLeaveQuestion));

    [RelayCommand]
    private void PickMatch(TaskAlert alert)
    {
        OpenAlert(alert);
        Search.Clear();
    }

    partial void OnShowArchivedChanged(bool value) => Refresh();

    /// <summary>
    /// Moves a queued task to a drop target after validating both snapshots on the board.
    /// </summary>
    /// <param name="source">
    /// Dragged card.
    /// </param>
    /// <param name="target">
    /// Destination card.
    /// </param>
    public Task DropCardAsync(WorkItem source, WorkItem target) =>
        ChangeAsync(() => _board.MoveTo(source.Id, target.Id));

    [RelayCommand]
    private async Task GitAsync(string operation, CancellationToken token)
    {
        if (Selected == null) return;
        var item = Selected;
        try
        {
            var action = Enum.Parse<GitAction>(operation);
            GitStatus = "Checking repository…";
            var expected = action == GitAction.CommitSelected && Changes != null
                ? Changes with { SelectedPaths = SelectedPaths() } : Changes;
            var snapshot = await _board.GitAsync(item, action, expected, token);
            if (action == GitAction.MergeAndAccept && !snapshot.HasConflicts) Refresh();
            if (Selected?.Id != item.Id) return;
            Changes = snapshot;
            var message = action switch
            {
                GitAction.Push => "Pushed   ·   ",
                GitAction.Commit or GitAction.CommitSelected => "Committed   ·   ",
                GitAction.MergeAndAccept when !snapshot.HasConflicts => "Merged and accepted   ·   ",
                GitAction.Merge when !snapshot.HasConflicts => "Merged   ·   ",
                _ => ""
            };
            GitStatus = snapshot.Removed ? $"Merged worktree removed   ·   branch retained   ·   {snapshot.Branch}" :
                snapshot.HasConflicts ? $"Merge stopped   ·   conflicts with {snapshot.Target}" :
                action == GitAction.CheckMerge ?
                    $"No conflicts with {snapshot.Target} at {snapshot.TargetCommit[..SHORT_SHA]}" :
                item.Isolated
                ? $"{message}{snapshot.Branch}   →   {snapshot.Target}   ·   {snapshot.Commit[..SHORT_SHA]}"
                : $"Shared checkout   ·   {snapshot.Branch}   ·   All local changes since HEAD";
        }
        catch (Exception error)
        {
            if (!ReferenceEquals(item, Selected)) return;
            if (operation is not (nameof(GitAction.PullStatus) or nameof(GitAction.CreatePull)))
                Changes = null;
            GitStatus = error.GetBaseException().Message;
        }
    }

    private void UpdateActivity()
    {
        if (Selected?.StartedAt is not { } start)
        {
            Activity = "";
            TaskWorking = false;
            TaskQuiet = false;
            return;
        }
        var now = DateTime.UtcNow;
        var duration = (Selected.CompletedAt ?? now) - start;
        var elapsed = $"{(int)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}";
        var state = Approval ? "Waiting for approval" : Asking ? "Waiting for your answer" : _transcript.Activity;
        var silence = now - (_transcript.LastActivity ?? start);
        TaskWorking = Selected.Stage == Stage.InProgress && !Selected.AwaitingInput && silence < _quietThreshold;
        TaskQuiet = Selected.Stage == Stage.InProgress && !Selected.AwaitingInput && silence >= _quietThreshold;
        if (TaskQuiet) state = $"No output for {(int)silence.TotalMinutes} min";
        else if (TaskWorking && state.Length == 0) state = "Starting task…";
        Activity = Active ? $"{state}   {elapsed}" : elapsed;
    }

    [RelayCommand]
    private Task ToggleProject()
    {
        if (Project == null) return Task.CompletedTask;
        var project = Project;
        return ChangeAsync(() => _board.SetQueuePaused(project.Id, !project.QueuePaused));
    }

    private static string Default(string value, string inherited, string fallback) =>
        !string.IsNullOrWhiteSpace(value) ? value : string.IsNullOrWhiteSpace(inherited) ? fallback : inherited;

    [RelayCommand]
    private void OpenTask(TaskAlert alert) => OpenAlert(alert);

    [RelayCommand]
    private void ShowOverview() => Choose(null);

    [RelayCommand]
    private void Choose(Project? project)
    {
        Project = project;
        RestoreSelection();
        Guard(() => _projectEditor.Remember(project));
        Refresh();
    }

    [RelayCommand]
    private void Select(WorkItem? task)
    {
        if (task != null) _inbox.Read(task.Id);
        _selection = task?.Id;
        if (Project != null)
        {
            if (task == null) Workspace.LastTasks.Remove(Project.Id.Value);
            else
            {
                Workspace.LastTasks[Project.Id.Value] = task.Id.Value;
                Remember(Workspace.RecentTasks, task.Id.Value);
            }
        }
        Refresh();
        if (task != null && Selected != null) TaskNavigationRequested?.Invoke();
    }

    /// <summary>
    /// Applies a confirmed change to the original card even if the UI refreshes while the dialog is open.
    /// </summary>
    /// <param name="access">
    /// Snapshot presented for confirmation.
    /// </param>
    public Task ChangeAccessAsync(TaskAccess access) =>
        ChangeAsync(() => _board.SetFullAccess(access.Item, !access.Granted));

    [RelayCommand]
    private Task Toggle() => ChangeAsync(() => _board.Schedule(!_board.Running));

    Task ITaskInteraction.ChangeAsync(Action change, Action? after) => ChangeAsync(change, after);
    IEnumerable<TaskAttachment> ITaskInteraction.Files => FeedbackFiles;

    void ITaskInteraction.FeedbackSent(WorkItemId id, string text, IReadOnlyList<TaskAttachment> files)
    {
        if (_reviews.Submitted(id, text, files) && _feedbackTask == id) LoadFeedback(null);
        CollectScreenshots();
    }

    void ITaskInteraction.Deleted()
    {
        _reviews.Reconcile(_board.Snapshot());
        _selection = null;
        Refresh();
        CollectScreenshots();
    }

    private void Apply(Action<WorkItem> action) => Guard(() =>
    {
        if (Selected == null) return;
        action(Selected);
        Refresh();
    });

    public IAsyncRelayCommand UpCommand => _commands.UpCommand;
    public IAsyncRelayCommand DownCommand => _commands.DownCommand;
    public IAsyncRelayCommand RunCommand => _commands.RunCommand;
    public IAsyncRelayCommand FreshCommand => _commands.FreshCommand;
    public IAsyncRelayCommand StopCommand => _commands.StopCommand;
    public IAsyncRelayCommand SendCommand => _commands.SendCommand;
    public IAsyncRelayCommand ApproveCommand => _commands.ApproveCommand;
    public IAsyncRelayCommand DeclineCommand => _commands.DeclineCommand;
    public IAsyncRelayCommand ReopenCommand => _commands.ReopenCommand;
    public IAsyncRelayCommand RequestChangesCommand => _commands.RequestChangesCommand;
    public IAsyncRelayCommand DoneCommand => _commands.DoneCommand;
    public IAsyncRelayCommand DeleteCommand => _commands.DeleteCommand;

    [RelayCommand]
    private void OpenPlan()
    {
        if (Project == null) return;
        Planning = true;
        PlanStatus = "";
        Goal = "";
        Proposal = [];
    }

    [RelayCommand]
    private void ClosePlan()
    {
        GenerateCommand.Cancel();
        Planning = false;
    }

    [RelayCommand]
    private async Task GenerateAsync(CancellationToken token)
    {
        if (Project == null) return;
        try
        {
            PlanStatus = "Generating a read-only proposal…";
            Proposal = [];
            var response = await _board.PlanAsync(Project.Id, Goal, token);
            token.ThrowIfCancellationRequested();
            if (_models.Count == 0) await RefreshModelsAsync(token);
            token.ThrowIfCancellationRequested();
            Proposal = PlanRow.Create(response, Project, _models);
            PlanStatus = $"Review {Proposal.Length} proposed tasks before adding them.";
        }
        catch (OperationCanceledException) { PlanStatus = "Cancelled"; }
        catch (Exception error) { PlanStatus = error.GetBaseException().Message; }
    }

    /// <summary>
    /// Applies one roadmap path and scheduling priority to queued cards.
    /// </summary>
    /// <param name="items">
    /// Selected tasks.
    /// </param>
    /// <param name="route">
    /// Milestone through story.
    /// </param>
    /// <param name="priority">
    /// Scheduling band.
    /// </param>
    public Task PlanTasksAsync(WorkItem[] items, string route, Priority priority) =>
        WriteAsync(() => _board.PlanTasks(items, route, priority));

    /// <summary>
    /// Builds a project usage comparison on a background worker.
    /// </summary>
    /// <param name="token">
    /// Window cancellation.
    /// </param>
    public Task<string> AnalyticsAsync(CancellationToken token)
    {
        var items = Roadmap;
        return Task.Run(() => ProjectReport.Create(items, _board, token), token);
    }

    public IReadOnlyList<WorkItem> Roadmap => Project == null ? [] : _board.Tasks(Project.Id);

    [RelayCommand]
    private async Task AddPlan()
    {
        if (Project == null || GenerateCommand.IsRunning) return;
        try
        {
            var tasks = BuildProposal();
            await WriteAsync(() => _board.EnqueuePlan(tasks));
            Planning = false;
            Select(tasks[0]);
        }
        catch (Exception error) { PlanStatus = error.GetBaseException().Message; }
    }

    [RelayCommand]
    private void Edit(string mode)
    {
        Editor = _drafts.Open(mode, Project, Selected, _models);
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
                Editor.Attachments.Add(_library.Attachments.Read(path));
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
        if (!Editor.Creating && string.IsNullOrWhiteSpace(Editor.Title)) Editor.Title = Path.GetFileName(path);
    }

    [RelayCommand]
    private void Cancel()
    {
        if (!Editor.EditingTask) Editing = false;
        else KeepDraftCommand.Execute(null);
    }

    [RelayCommand]
    private async Task DiscardTaskDraft()
    {
        if (!Editing || !Available || !Editor.EditingTask) return;
        Available = false;
        try
        {
            await _drafts.DiscardConfirmedAsync();
            Editing = false;
            CollectScreenshots();
        }
        catch (Exception error) { Editor.Error = error.GetBaseException().Message; }
        finally { Available = true; }
    }

    /// <summary>
    /// Persists the latest open task draft before the window closes.
    /// </summary>
    public async Task<bool> FlushDraftAsync()
    {
        if (Editing && Editor.EditingTask && !await _drafts.SaveAsync(true)) return false;
        await _autosave.FlushAsync();
        return true;
    }

    [RelayCommand]
    private async Task KeepDraft()
    {
        if (!Editing || !Available || !Editor.EditingTask) return;
        Available = false;
        try
        {
            if (await _drafts.SaveAsync(true)) Editing = false;
        }
        finally { Available = true; }
    }

    [RelayCommand]
    private void SaveTemplate() => Guard(_drafts.SaveTemplate);

    [RelayCommand]
    private void UseTemplate(string name) => _drafts.UseTemplate(name, Project, _models);

    [RelayCommand]
    private void RemoveTemplate(string name) => Guard(() => _drafts.RemoveTemplate(name));

    [RelayCommand]
    private async Task SaveStandards()
    {
        try
        {
            var name = Editor.PresetName.Trim();
            var standards = _library.Data.Standards;
            if (name.Length == 0 || !standards.TryAdd(name, Editor.Standards()))
                throw new ArgumentException("Choose a new name for these standards.");
            try { await _library.SaveAsync(); }
            catch { standards.Remove(name); throw; }
            Editor.Presets = standards.Keys.Order().ToArray();
            Editor.PresetName = "";
            Editor.Error = "";
        }
        catch (Exception error) { Editor.Error = error.Message; }
    }

    [RelayCommand]
    private void UseStandards(string name)
    {
        if (_library.Data.Standards.TryGetValue(name, out var standards)) Editor.ApplyStandards(standards);
    }

    [RelayCommand]
    private async Task Save()
    {
        try
        {
            if (Editor.IsDefaults)
            {
                if (!Available) return;
                Available = false;
                try
                {
                    await _library.SaveDefaultsAsync(new WorkspaceData
                    {
                        DefaultModel = Editor.Picker.Model.Value, DefaultEffort = Editor.Picker.Effort.Value,
                        LargeText = Editor.LargeText, Notifications = Editor.Notifications,
                        MinimizeToTray = Editor.MinimizeToTray, Chime = Editor.Chime,
                        AutomaticUpdates = Editor.AutomaticUpdates
                    });
                }
                finally { Available = true; }
                OnPropertyChanged(nameof(ReaderFontSize));
                Editing = false;
                return;
            }
            if (string.IsNullOrWhiteSpace(Editor.Title))
                throw new ArgumentException($"{Editor.Label} is required.");
            if (Editor.EditingProject)
            {
                if (!Available) throw new InvalidOperationException("Wait for the previous operation to complete.");
                Available = false;
                (Project Project, IdeaEditor? Discussion) saved;
                try { saved = await _projectEditor.SaveAsync(Editor); }
                finally { Available = true; }
                Projects = _board.Projects();
                Choose(saved.Project);
                Editing = false;
                if (saved.Discussion != null) DiscussionRequested?.Invoke(saved.Discussion);
                return;
            }
            else
            {
                var item = Editor.TaskDraft(Project!.Id);
                var original = Editor.OriginalTask;
                await WriteAsync(() =>
                {
                    if (original == null) _board.Save(item);
                    else _board.EditTask(original, item);
                });
                Select(item);
                Editing = false;
                _drafts.Discard();
            }
        }
        catch (Exception e) { Editor.Error = e.Message; }
    }

    [ObservableProperty] public partial BoardEditor Editor { get; set; } = new("Add", null, null, new());
    private IReadOnlyList<Project> Projects { get; set; }
    [ObservableProperty] public partial ProjectLink[] Sidebar { get; set; } = [];
    [ObservableProperty] public partial bool TaskQuiet { get; set; }
    [ObservableProperty] public partial bool TaskWorking { get; set; }
    [ObservableProperty] public partial string Activity { get; set; } = "";
    [ObservableProperty] public partial string ProjectAction { get; set; } = "";
    [ObservableProperty] public partial string TaskSaveHint { get; set; } = "";
    [ObservableProperty] public partial string QueueStatus { get; set; } = "";
    [ObservableProperty] public partial string Execution { get; set; } = "";
    [ObservableProperty] public partial Project? Project { get; set; }
    [ObservableProperty] public partial WorkItem? Selected { get; set; }
    [ObservableProperty] public partial Lane[] Lanes { get; set; } = [];
    [ObservableProperty] public partial bool HasProject { get; set; }
    [ObservableProperty] public partial bool Welcome { get; set; }
    [ObservableProperty] public partial bool HasFlow { get; set; }
    [ObservableProperty] public partial bool HasTask { get; set; }
    [ObservableProperty] public partial bool Planning { get; set; }
    [ObservableProperty] public partial string Goal { get; set; } = "";
    [ObservableProperty] public partial string PlanStatus { get; set; } = "";
    [ObservableProperty] public partial PlanRow[] Proposal { get; set; } = [];
    [ObservableProperty] public partial string Prerequisites { get; set; } = "";
    [ObservableProperty] public partial string QueueExplanation { get; set; } = "";
    [ObservableProperty] public partial bool Queued { get; set; }
    [ObservableProperty] public partial bool Asking { get; set; }
    [ObservableProperty] public partial bool Approval { get; set; }
    [ObservableProperty] public partial bool Blocked { get; set; }
    [ObservableProperty] public partial bool Active { get; set; }
    [ObservableProperty] public partial TaskAccess? Access { get; set; }
    [ObservableProperty] public partial bool Editable { get; set; }
    [ObservableProperty] public partial bool Deletable { get; set; }
    [ObservableProperty] public partial bool Retryable { get; set; }
    [ObservableProperty] public partial GitReview? Changes { get; set; }
    [ObservableProperty] public partial string GitStatus { get; set; } = "";
    public BoardSearch Search { get; }
    [ObservableProperty] public partial bool ShowArchived { get; set; }
    [ObservableProperty] public partial string ArchiveAction { get; set; } = "Archive";
    [ObservableProperty] public partial string Limits { get; set; } = "";
    public System.Collections.ObjectModel.ObservableCollection<AttentionRequest> Requests => _inbox.Requests;
    /// <summary>
    /// Opens an isolated editor for shared agents and workflow templates.
    /// </summary>
    public AgentsEditor EditAgents() => new(_library, _catalog, _models);

    /// <summary>
    /// Creates an isolated graph editor for this workspace.
    /// </summary>
    public GraphDesigner Design() => new(_library);

    [ObservableProperty] public partial bool Available { get; set; } = true;
    /// <summary>
    /// Saves the cleanup interval separately from the active settings draft.
    /// </summary>
    /// <param name="days">
    /// Positive retention period, or zero to keep all log entries.
    /// </param>
    public async Task SaveRetentionAsync(int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        var old = Workspace.RetentionDays;
        Workspace.RetentionDays = days;
        try { await _library.SaveAsync(); }
        catch
        {
            Workspace.RetentionDays = old;
            throw;
        }
    }

    public bool CanStageRestore => !Running && !_board.Snapshot().Any(t => t.Stage == Stage.InProgress ||
        t.AwaitingInput);
    /// <summary>
    /// Rechecks the local scheduling window off the dispatcher.
    /// </summary>
    /// <param name="pressure">
    /// Latest resource hold reason, or null when only the limits have changed.
    /// </param>
    public Task<string> SampleAsync(string? pressure)
    {
        var limits = Workspace.Machine;
        return _worker.RunAsync(() =>
        {
            _board.Machine(limits, pressure);
            return _board.HoldReason;
        });
    }

    /// <summary>
    /// Returns seven-day task usage from local observations.
    /// </summary>
    public string UsageReport() => _board.UsageReport();

    public WorkspaceData Workspace => _library.Data;
    public DashboardViewModel Dashboard { get; } = new();
    [ObservableProperty] public partial bool Overview { get; set; }
    [ObservableProperty] public partial bool Connected { get; set; }
    public AttemptHistory Attempts => _transcript.Attempts;
    public IEnumerable<ConversationMessage> Conversation => _transcript.Conversation;
    [ObservableProperty] public partial bool CanContinue { get; set; }
    [ObservableProperty] public partial bool Accepted { get; set; }
    [ObservableProperty] public partial string Feedback { get; set; } = "";
    [ObservableProperty] public partial bool Review { get; set; }
    [ObservableProperty] public partial bool Running { get; set; }
    [ObservableProperty] public partial bool Editing { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(History))]
    public partial LogSnapshot LogSnapshot { get; set; } = new("");
    public string History { get => LogSnapshot.Text; set => LogSnapshot = new LogSnapshot(value); }
    [ObservableProperty] public partial AttentionRequest? NextRequest { get; set; }
    public bool CanLeaveQuestion => string.IsNullOrWhiteSpace(Answer);
    [ObservableProperty] public partial string Answer { get; set; } = "";
    [ObservableProperty] public partial string ModelStatus { get; set; } = "";
    [ObservableProperty] public partial string ModelError { get; set; } = "";

    public event Action<IReadOnlyList<Project>, WorkItem[]>? BoardChanged;
    /// <summary>
    /// Requests that the view reveal a card after explicit navigation, including a repeated selection.
    /// </summary>
    public event Action? TaskNavigationRequested;
    public event Action<IdeaEditor>? DiscussionRequested;
    public event Action<TaskAlert>? Attention;

    public double ReaderFontSize => _library.Data.LargeText ? LARGE_TEXT : NORMAL_TEXT;

    private const int NORMAL_TEXT = 16;
    private const int LARGE_TEXT = 20;
    private readonly IBoardWorker _worker;
    private long _request;
    private bool _reading;
    private bool _pendingPage;
    private WorkItemId? _logOwner;
    private bool _following = true;
    private HistoryPage _page = new([], false, false);
    private readonly IWorkspaceLibrary _library;
    private readonly DraftAutosave _autosave;
    private readonly ReviewDraftSession _reviews;
    private readonly TaskDraftSession _drafts;
    private DispatchStatus? _dispatch;
    private ProjectId? _queueProject;
    private long _queueRevision;
    private readonly BoardLanes _lanes = new();
    private readonly BoardInbox _inbox = new();
    private readonly TaskCommands _commands;
    private readonly ProjectEditorSession _projectEditor;
    private static readonly TimeSpan _quietThreshold = TimeSpan.FromMinutes(5);
    private readonly IModelCatalog _catalog;
    private IReadOnlyList<AgentModel> _models = [];
    private readonly IBoard _board;
    private readonly IDesktopActions _desktop;
    private readonly Transcript _transcript = new();
    private WorkItemId? _selection;
    private WorkItemId? _feedbackTask;
    private long _stateRevision = -1;
    private long _revision;
}
