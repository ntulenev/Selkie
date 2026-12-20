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
        Projects = board.Projects();
        Project = Projects.FirstOrDefault(p => p.Id.Value == library.Data.LastProject);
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
        if (Editing && Editor.EditingTask) SaveDraft();
        if (_revision != _board.Revision) Guard(Refresh);
        else if (Active) UpdateActivity();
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
        Choose(project);
        Select(item);
    }

    private void RefreshAlerts()
    {
        var current = _alerts;
        if (_stateRevision != _board.StateRevision)
        {
            _stateRevision = _board.StateRevision;
            Projects = _board.Projects();
            Project = Projects.FirstOrDefault(p => p.Id == Project?.Id);
            var owners = Projects.ToDictionary(p => p.Id);
            var items = _board.Snapshot().Where(t => owners.ContainsKey(t.ProjectId)).ToArray();
            Dashboard.Update(Projects, items);
            BoardChanged?.Invoke(Projects, items);
            current = items.Where(t => t.Stage is Stage.Blocked or Stage.Review)
                .ToDictionary(t => t.Id, t => new TaskAlert(owners[t.ProjectId], t));
        }
        _unread.RemoveWhere(id => !current.ContainsKey(id));
        foreach (var (id, alert) in current)
        {
            if (_alerts.TryGetValue(id, out var previous) && ReferenceEquals(previous.Item, alert.Item)) continue;
            if (!_initialized && !alert.Item.AwaitingInput) continue;
            _unread.Add(id);
            if (_initialized) Attention?.Invoke(alert);
        }
        _initialized = true;
        if (current != _alerts)
        {
            foreach (var request in Requests.ToArray())
                if (!current.TryGetValue(request.Alert.Item.Id, out var alert) ||
                    !ReferenceEquals(request.Alert.Item, alert.Item) || request.Alert.Project != alert.Project)
                    Requests.Remove(request);
            var shown = Requests.Select(r => r.Alert.Item.Id).ToHashSet();
            foreach (var alert in current.Values.Where(a => !shown.Contains(a.Item.Id)))
            {
                var request = new AttentionRequest(alert, RespondInline);
                if (alert.Item.AwaitingInput) Requests.Insert(0, request);
                else Requests.Add(request);
            }
            _alerts = current;
        }
        var links = Projects.Select(p => new ProjectLink(p, p.Id == Project?.Id,
            current.Values.Count(a => a.Project.Id == p.Id && _unread.Contains(a.Item.Id)))).ToArray();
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
    public MemoryEditor EditMemory() => new(_board, _worker,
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
    public void SaveLayout() => Guard(_library.Save);

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception error) { _desktop.ReportError(error.GetBaseException().Message); }
    }

    private void Refresh()
    {
        _revision = _board.Revision;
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
        Prerequisites = selected == null || Project == null || selected.Dependencies.IsEmpty ? "" :
            "Requires " + string.Join(", ", _board.Tasks(Project.Id)
                .Where(t => selected.Dependencies.Contains(t.Id.Value)).Select(t => $"{t.Title} ({t.Stage})"));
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
        CanContinue = Review && selected?.ThreadId != null;
        if (_feedbackTask != selected?.Id)
        {
            _feedbackTask = selected?.Id;
            ResetNotes();
            Feedback = "";
            if (FeedbackFiles.Count > 0)
            {
                FeedbackFiles.Clear();
                CollectScreenshots();
            }
        }
        UpdateActivity();
        Limits = UsageViewModel.DescribeLimits(_board.Limits);
        Running = _board.Running;
        ProjectAction = Project?.QueuePaused == true ? "Resume project" : "Pause project";
        QueueStatus = Project?.QueuePaused == true ? "Project paused" :
            Project?.WaitForReview == true && tasks.Any(t => t.Stage == Stage.Review) ? "Waiting for review" : "";
        Summary = $"{tasks.Length} tasks   /   {tasks.Count(t => t.Stage == Stage.Todo)} queued";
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
        History = _transcript.Read(page, _logOwner);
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
        item.Stage == Stage.Done && _library.Data.Archived.Contains(item.Id.Value);

    [RelayCommand]
    private void Archive() => Apply(item =>
    {
        if (item.Stage != Stage.Done) return;
        if (!_library.Data.Archived.Remove(item.Id.Value)) _library.Data.Archived.Add(item.Id.Value);
        _library.Save();
        _selection = null;
    });

    [RelayCommand]
    private async Task Search()
    {
        var query = Query;
        try
        {
            SearchStatus = "Searching…";
            var found = string.IsNullOrWhiteSpace(query) ? [] : await _worker.RunAsync(() => _board.Search(query));
            if (Query != query)
            {
                SearchStatus = "";
                return;
            }
            Matches = found.Select(t => new TaskAlert(Projects.Single(p => p.Id == t.ProjectId), t)).ToArray();
            SearchStatus = string.IsNullOrWhiteSpace(query) ? "" : $"{Matches.Length} matches";
        }
        catch (Exception error)
        {
            SearchStatus = "";
            _desktop.ReportError(error.GetBaseException().Message);
        }
    }

    [RelayCommand]
    private void PickMatch(TaskAlert alert)
    {
        if (IsArchived(alert.Item)) ShowArchived = true;
        OpenAlert(alert);
        Matches = [];
        SearchStatus = "";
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
    private Task ToggleProject()
    {
        if (Project == null) return Task.CompletedTask;
        var changed = Project with { QueuePaused = !Project.QueuePaused };
        return ChangeAsync(() => _board.Save(changed));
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
        if (_library.Data.LastProject != project?.Id.Value)
        {
            _library.Data.LastProject = project?.Id.Value;
            Guard(_library.Save);
        }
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
    private Task Toggle() => ChangeAsync(() => _board.Schedule(!_board.Running));

    private Task ChangeSelectedAsync(Action<WorkItem> change) =>
        Selected is { } item ? ChangeAsync(() => change(item)) : Task.CompletedTask;

    private void Apply(Action<WorkItem> action) => Guard(() =>
    {
        if (Selected == null) return;
        action(Selected);
        Refresh();
    });

    [RelayCommand]
    private Task Up() => ChangeSelectedAsync(item => _board.Move(item.Id, true));

    [RelayCommand]
    private Task Down() => ChangeSelectedAsync(item => _board.Move(item.Id, false));

    [RelayCommand]
    private Task Run() => ChangeSelectedAsync(item => _board.Start(item.Id));

    [RelayCommand]
    private Task Fresh() => ChangeSelectedAsync(item => _board.Start(item.Id, fresh: true));

    [RelayCommand]
    private Task Stop() => ChangeSelectedAsync(item => _board.Stop(item.Id));

    [RelayCommand]
    private Task Send()
    {
        var answer = Answer;
        return ChangeSelectedAsync(item => _board.Respond(item, HumanReply.Answer(answer)));
    }

    [RelayCommand]
    private Task Approve() => ChangeSelectedAsync(item => _board.Respond(item, HumanReply.Decide(true)));

    [RelayCommand]
    private Task Decline() => ChangeSelectedAsync(item => _board.Respond(item, HumanReply.Decide(false)));

    [RelayCommand]
    private Task Reopen()
    {
        if (Selected is not { } item) return Task.CompletedTask;
        return ChangeAsync(() => _board.Reopen(item.Id), () =>
        {
            if (_library.Data.Archived.Remove(item.Id.Value)) _library.Save();
        });
    }

    [RelayCommand]
    private Task RequestChanges()
    {
        if (Selected is not { } item) return Task.CompletedTask;
        var feedback = Feedback;
        var files = FeedbackFiles.ToArray();
        return ChangeAsync(() => _board.RequestChanges(item, feedback, files), () =>
        {
            Feedback = "";
            FeedbackFiles.Clear();
            CollectScreenshots();
        });
    }

    [RelayCommand]
    private Task Done() => ChangeSelectedAsync(item => _board.Accept(item.Id));

    [RelayCommand]
    private Task Delete()
    {
        if (Selected is not { } item || !_desktop.ConfirmDeletion(item.Title)) return Task.CompletedTask;
        return ChangeAsync(() => _board.Delete(item.Id), () =>
        {
            if (Workspace.ReviewNotes.RemoveAll(n => n.TaskId == item.Id.Value) > 0) _library.Save();
            CollectScreenshots();
            _selection = null;
        });
    }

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
            Proposal = PlanRow.Parse(response, Project, _models);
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
            if (Proposal.Length == 0) throw new ArgumentException("Generate a proposal first.");
            var tasks = new List<WorkItem>();
            foreach (var row in Proposal) tasks.Add(row.Build(Project.Id, tasks).WithWorkflow(Project.Policy.DefaultWorkflow));
            await WriteAsync(() => _board.EnqueuePlan(tasks));
            Planning = false;
            Select(tasks[0]);
        }
        catch (Exception error) { PlanStatus = error.GetBaseException().Message; }
    }

    [RelayCommand]
    private void Edit(string mode)
    {
        var editor = new BoardEditor(mode, Project, Selected, _library.Data);
        if (editor.EditingTask && Project != null)
            editor.Candidates = _board.Tasks(Project.Id).Where(t => mode != "Edit" || t.Id != Selected?.Id)
                .Select(t => new Prerequisite(t,
                    mode == "Edit" && Selected?.Dependencies.Contains(t.Id.Value) == true)).ToArray();
        editor.Presets = _library.Data.Standards.Keys.Order().ToArray();
        editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
        // Publish only after the non-observable candidate list is populated for WPF.
        Editor = editor;
        _draftKey = mode switch
        {
            "Edit" => $"task-{Selected?.Id.Value}",
            "Duplicate" => $"copy-{Selected?.Id.Value}",
            _ => $"new-{Project?.Id.Value}"
        };
        if (Editor.EditingTask && _library.Data.Drafts.TryGetValue(_draftKey, out var saved))
        {
            Editor.Restore(saved, Project, _models);
            Editor.DraftStatus = "Draft restored";
        }
        Editor.Picker.Populate(_models);
        _lastDraft = Editor.Snapshot();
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
    private void Cancel() => Guard(() =>
    {
        DiscardDraft();
        Editing = false;
    });

    private void DiscardDraft()
    {
        if (Editor.EditingTask && _library.Data.Drafts.Remove(_draftKey)) _library.Save();
        CollectScreenshots();
    }

    private bool SaveDraft(bool force = false)
    {
        try
        {
            var next = Editor.Snapshot();
            if (!force && _lastDraft != null && next.Files.SequenceEqual(_lastDraft.Files)
                && next.Dependencies!.SequenceEqual(_lastDraft.Dependencies!)
                && next with { Files = _lastDraft.Files, Dependencies = _lastDraft.Dependencies } == _lastDraft)
                return true;
            _library.Data.Drafts[_draftKey] = next;
            if (force)
            {
                _library.Save();
                _lastDraft = next;
                CollectScreenshots();
                Editor.DraftStatus = "Draft saved";
            }
            else
            {
                _lastDraft = next;
                _ = AutosaveAsync(Editor, next);
            }
            return true;
        }
        catch (Exception error)
        {
            Editor.DraftStatus = "";
            Editor.Error = error.GetBaseException().Message;
            return false;
        }
    }

    private async Task AutosaveAsync(BoardEditor editor, TaskPreset snapshot)
    {
        try
        {
            editor.DraftStatus = "Saving…";
            await _library.SaveAsync();
            if (!ReferenceEquals(snapshot, _lastDraft) || !ReferenceEquals(Editor, editor)) return;
            CollectScreenshots();
            editor.DraftStatus = "Draft saved";
        }
        catch (Exception error)
        {
            if (!ReferenceEquals(snapshot, _lastDraft) || !ReferenceEquals(Editor, editor)) return;
            _lastDraft = null;
            editor.DraftStatus = "";
            editor.Error = error.GetBaseException().Message;
        }
    }

    /// <summary>
    /// Persists the latest open task draft before the window closes.
    /// </summary>
    public void FlushDraft()
    {
        if (Editing && Editor.EditingTask) SaveDraft(true);
    }

    [RelayCommand]
    private void KeepDraft()
    {
        if (SaveDraft(true)) Editing = false;
    }

    [RelayCommand]
    private void SaveTemplate() => Guard(() =>
    {
        var name = Editor.TemplateName.Trim();
        if (string.IsNullOrEmpty(name) || !_library.Data.Templates.TryAdd(name, Editor.Snapshot(template: true)))
        {
            Editor.Error = "Enter a new template name.";
            return;
        }
        Editor.Error = "";
        _library.Save();
        Editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
        Editor.TemplateName = "";
    });

    [RelayCommand]
    private void UseTemplate(string name) =>
        Editor.Restore(_library.Data.Templates[name] with { Files = Editor.Attachments.ToArray() }, Project, _models);

    [RelayCommand]
    private void RemoveTemplate(string name) => Guard(() =>
    {
        _library.Data.Templates.Remove(name);
        _library.Save();
        Editor.Templates = _library.Data.Templates.Keys.Order().ToArray();
    });

    [RelayCommand]
    private void SaveStandards()
    {
        try
        {
            var name = Editor.PresetName.Trim();
            var standards = _library.Data.Standards;
            if (name.Length == 0 || !standards.TryAdd(name, Editor.Standards()))
                throw new ArgumentException("Choose a new name for these standards.");
            try { _library.Save(); }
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
                var data = _library.Data;
                data.DefaultModel = Editor.Picker.Model.Value;
                data.DefaultEffort = Editor.Picker.Effort.Value;
                data.LargeText = Editor.LargeText;
                data.Notifications = Editor.Notifications;
                data.MinimizeToTray = Editor.MinimizeToTray;
                data.Chime = Editor.Chime;
                data.AutomaticUpdates = Editor.AutomaticUpdates;
                _library.Save();
                OnPropertyChanged(nameof(ReaderFontSize));
                Editing = false;
                return;
            }
            if (string.IsNullOrWhiteSpace(Editor.Title))
                throw new ArgumentException($"{Editor.Label} is required.");
            if (Editor.EditingProject)
            {
                var project = Editor.ProjectDraft();
                if (Editor.Creating)
                {
                    if (!Available) throw new InvalidOperationException("Wait for the previous operation to complete.");
                    var draft = Editor.FromIdea
                        ? new IdeaEditor(_board, _worker, _desktop, _catalog, _library, project, _models)
                            .FirstDraft(project.Name, Editor.IdeaText)
                        : null;
                    Available = false;
                    Editor.DraftStatus = "Initializing Git…";
                    try
                    {
                        await Task.Run(() => _board.CreateProjectAsync(project, draft, CancellationToken.None));
                    }
                    finally
                    {
                        Available = true;
                        Editor.DraftStatus = "";
                    }
                    Projects = _board.Projects();
                    Choose(Projects.Single(p => p.Id == project.Id));
                    Editing = false;
                    if (draft != null)
                        DiscussionRequested?.Invoke(new IdeaEditor(_board, _worker, _desktop, _catalog, _library,
                            project, _models, draft.Id));
                    return;
                }
                await WriteAsync(() => _board.Save(project));
                Projects = _board.Projects();
                Choose(Projects.Single(p => p.Id == project.Id));
            }
            else
            {
                var item = Editor.TaskDraft(Project!.Id);
                await WriteAsync(() => _board.Save(item));
                Select(item);
                Editing = false;
                DiscardDraft();
            }
            Editing = false;
        }
        catch (Exception e) { Editor.Error = e.Message; }
    }

    [ObservableProperty] public partial BoardEditor Editor { get; set; } = new("Add", null, null, new());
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
    [ObservableProperty] public partial bool HasFlow { get; set; }
    [ObservableProperty] public partial bool HasTask { get; set; }
    [ObservableProperty] public partial bool Planning { get; set; }
    [ObservableProperty] public partial string Goal { get; set; } = "";
    [ObservableProperty] public partial string PlanStatus { get; set; } = "";
    [ObservableProperty] public partial PlanRow[] Proposal { get; set; } = [];
    [ObservableProperty] public partial string Prerequisites { get; set; } = "";
    [ObservableProperty] public partial bool Queued { get; set; }
    [ObservableProperty] public partial bool Asking { get; set; }
    [ObservableProperty] public partial bool Approval { get; set; }
    [ObservableProperty] public partial bool Blocked { get; set; }
    [ObservableProperty] public partial bool Active { get; set; }
    [ObservableProperty] public partial bool Editable { get; set; }
    [ObservableProperty] public partial bool Deletable { get; set; }
    [ObservableProperty] public partial bool Retryable { get; set; }
    [ObservableProperty] public partial GitReview? Changes { get; set; }
    [ObservableProperty] public partial string GitStatus { get; set; } = "";
    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial string SearchStatus { get; set; } = "";
    [ObservableProperty] public partial TaskAlert[] Matches { get; set; } = [];
    [ObservableProperty] public partial bool ShowArchived { get; set; }
    [ObservableProperty] public partial string ArchiveAction { get; set; } = "Archive";
    [ObservableProperty] public partial string Limits { get; set; } = "";
    public System.Collections.ObjectModel.ObservableCollection<AttentionRequest> Requests { get; } = [];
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
    public void SaveRetention(int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        var old = Workspace.RetentionDays;
        Workspace.RetentionDays = days;
        try { _library.Save(); }
        catch
        {
            Workspace.RetentionDays = old;
            throw;
        }
    }

    public bool CanStageRestore => !Running && !_board.Snapshot().Any(t => t.Stage == Stage.InProgress ||
        t.AwaitingInput);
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
    [ObservableProperty] public partial string History { get; set; } = "";
    [ObservableProperty] public partial string Answer { get; set; } = "";
    [ObservableProperty] public partial string ModelStatus { get; set; } = "";
    [ObservableProperty] public partial string ModelError { get; set; } = "";

    public event Action<IReadOnlyList<Project>, WorkItem[]>? BoardChanged;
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
    private string _draftKey = "";
    private TaskPreset? _lastDraft;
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
    private long _stateRevision = -1;
    private long _revision;
}
