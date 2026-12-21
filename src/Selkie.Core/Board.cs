using System.Collections.Immutable;
using Microsoft.Extensions.Logging;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Serializes board transitions and enforces exclusive access to shared checkouts.
/// </summary>
public sealed partial class Board : IBoard, IAsyncDisposable
{
    /// <summary>
    /// Restores snapshots and converts abandoned sessions into retryable blockers.
    /// </summary>
    /// <param name="store">
    /// Local durable board.
    /// </param>
    /// <param name="agent">
    /// Session adapter.
    /// </param>
    /// <param name="logger">
    /// Application diagnostic log.
    /// </param>
    /// <param name="repositories">
    /// Checkout availability check.
    /// </param>
    /// <param name="git">
    /// Isolated task workspace provider.
    /// </param>
    /// <param name="verifier">
    /// Host-side checks selected per project.
    /// </param>
    /// <param name="probe">
    /// Optional host preflight for interactive desktop sessions.
    /// </param>
    /// <param name="catalog">
    /// Optional provider models for adaptive task defaults.
    /// </param>
    public Board(IBoardStore store, ICodingAgent agent, ILogger<Board> logger, IRepositoryProbe repositories,
        IGitWorkspace git, IVerifier verifier, IEnvironmentProbe? probe = null, IModelCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(git);
        _catalog = catalog;
        _probe = probe;
        _git = git;
        ArgumentNullException.ThrowIfNull(verifier);
        _verifier = verifier;
        _repositories = repositories;
        _store = store;
        _agent = agent;
        _logger = logger;
        _projects = store.Projects().ToDictionary(p => p.Id);
        foreach (var project in _projects.Values) project.ValidateScheduling();
        _items = store.Tasks().ToDictionary(t => t.Id);
        _published = Capture(0);
        foreach (var task in _items.Values.ToArray())
            if (task.Stage == Stage.InProgress || task.AwaitingInput)
                Fail(task, Block.Interrupted, "Session interrupted. Retry to resume the saved thread.");
    }

    /// <inheritdoc/>
    public IReadOnlyList<Project> Projects()
    {
        return _published.Projects;
    }

    /// <inheritdoc/>
    public IReadOnlyList<WorkItem> Tasks(ProjectId project)
    {
        return OrderedTasks(_published.Tasks, project);
    }

    private static WorkItem[] OrderedTasks(IEnumerable<WorkItem> items, ProjectId project) =>
        items.Where(t => t.ProjectId == project).OrderBy(t => t.Stage)
            .ThenByDescending(t => t.Priority).ThenBy(t => t.Position).ToArray();

    /// <inheritdoc/>
    public IReadOnlyList<Entry> History(WorkItemId id, long after = 0, int limit = int.MaxValue) =>
        _store.History(id, after, limit);

    /// <inheritdoc/>
    public HistoryPage Page(WorkItemId id, long? cursor, bool forward) => _store.Page(id, cursor, forward);

    /// <inheritdoc/>
    public void Save(Project project, Project? original = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.ValidateScheduling();
        if (!_repositories.Exists(project.Path))
            throw new ArgumentException("Select the root directory of a local Git repository.");
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (_gitBusy.Contains(project.Id)) throw new InvalidOperationException("Wait for Git to finish.");
            if (_projects.Values.Any(p => p.Id != project.Id && p.Path == project.Path))
                throw new InvalidOperationException("This repository is already registered.");
            var previous = _projects.GetValueOrDefault(project.Id);
            if (original != null && (previous == null || original with { QueuePaused = previous.QueuePaused } != previous))
                throw new InvalidOperationException("Project settings changed. Reopen the editor before saving.");
            if (previous != null && project.Path != previous.Path &&
                _items.Values.Any(t => t.ProjectId == project.Id))
                throw new InvalidOperationException("Create a new project for a different repository.");
            SaveProject(previous == null ? project : project with { QueuePaused = previous.QueuePaused });
        }
    }

    /// <inheritdoc/>
    public void SetQueuePaused(ProjectId id, bool paused)
    {
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (_gitBusy.Contains(id)) throw new InvalidOperationException("Wait for Git to finish.");
            var current = _projects[id];
            if (current.QueuePaused != paused) SaveProject(current with { QueuePaused = paused });
        }
    }

    private void SaveProject(Project project)
    {
        _store.Save(project);
        _projects[project.Id] = project;
        Publish();
        Dispatch();
    }

    /// <inheritdoc/>
    public void Save(WorkItem draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (!_projects.ContainsKey(draft.ProjectId)) throw new ArgumentException("Select a project.");
            ValidateDependencies([draft]);
            if (_items.TryGetValue(draft.Id, out var current))
            {
                RequireIdle(current);
                if (current.ProjectId != draft.ProjectId)
                    throw new InvalidOperationException("A task cannot change its owner.");
                Commit(current.Edit(draft.Title, draft.Description, draft.Priority, draft.Model, draft.Effort,
                    draft.Instructions).WithFullAccess(draft.FullAccess).WithAttachments(draft.Attachments)
                    .WithDependencies(draft.Dependencies).WithWorkflow(draft.Workflow),
                    "Task updated");
            }
            else
            {
                var last = _items.Values.Select(t => t.Position).DefaultIfEmpty().Max();
                Commit(draft.Place(checked(last + 1)), "Queued");
            }
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public Task<string> PreviewContextAsync(ProjectId id, string goal, CancellationToken token)
    {
        Project project;
        lock (_gate) project = _projects[id];
        return PreviewAsync(project, goal, Tasks(id), token);
    }

    private async Task<string> ContextAsync(Project project, string goal, CancellationToken token,
        IReadOnlyList<WorkItem>? tasks = null)
    {
        token.ThrowIfCancellationRequested();
        string[] paths = [];
        if (project.Policy.IncludeMap || project.Policy.IncludeSymbols)
            paths = await _git.IndexAsync(project.Path, token).ConfigureAwait(false);
        var context = ProjectContext.Compose(project, goal, paths);
        if (project.Policy.Knowledge.ShareSummaries)
            context += ProjectContext.Outcomes(tasks ??= Tasks(project.Id), goal);
        if (project.Policy.IncludeSymbols)
            context += await Task.Run(() => SourceMap.Describe(project.Path.Value, paths, goal, token), token);
        if (project.Policy.LearnCorrections)
        {
            var examples = (tasks ?? Tasks(project.Id)).Where(t => t.Stage == Stage.Done && t.FollowUp != null)
                .OrderByDescending(t => t.CompletedAt).Select(t => (t.Title, t.FollowUp!));
            context += ProjectContext.Examples(examples, goal);
        }
        return context.Trim();
    }

    /// <inheritdoc/>
    public async Task<string> PlanAsync(ProjectId project, string goal, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(goal);
        Project target;
        lock (_gate) target = _projects[project];
        const string instructions = """
            Plan only. Do not edit files or run builds. Return ONLY a JSON array with 1 to 50 objects in queue order.
            Use this exact shape and include acceptance criteria in description. Use 1-based task numbers for
            dependencies, referring to earlier tasks only. Priority is Low, Normal, High or Urgent.
            Model and effort are optional suggestions. Use empty strings to inherit project defaults.
            [{"title":"Task name","description":"Goal and criteria","priority":"Normal","dependsOn":[],
              "roadmap":"Milestone / Epic / Feature / Story","model":"","effort":""}]
            Requirements:
            """;
        var context = await ContextAsync(target, goal, token);
        var prompt = instructions + Environment.NewLine + goal;
        var guidance = target.Policy.Standards.Apply(target.Instructions);
        if (guidance.Length > 0) prompt += Environment.NewLine + guidance;
        if (context.Length > 0) prompt += Environment.NewLine + context;
        return await _agent.ExecuteAsync(Attempt.Analysis(target, prompt), token);
    }

    /// <inheritdoc/>
    public void EnqueuePlan(IReadOnlyList<WorkItem> drafts)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (drafts.Count == 0 || drafts.Any(t => t.ProjectId != drafts[0].ProjectId || t.Attempt != 0 ||
                    t.FullAccess || t.Stage != Stage.Todo || _items.ContainsKey(t.Id)) ||
                !_projects.ContainsKey(drafts[0].ProjectId))
                throw new ArgumentException("A plan requires new tasks for one registered project.");
            ValidateDependencies(drafts);
            var position = _items.Values.Select(t => t.Position).DefaultIfEmpty().Max();
            var items = drafts.Select(t => t.Place(checked(++position))).ToArray();
            _store.Save(items);
            foreach (var item in items) _items.Add(item.Id, item);
            Publish();
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public void PlanTasks(IReadOnlyList<WorkItem> items, string route, Priority priority)
    {
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (items.Count == 0 || items.DistinctBy(t => t.Id).Count() != items.Count ||
                items.Any(t => t.ProjectId != items[0].ProjectId || t.Stage != Stage.Todo ||
                    !ReferenceEquals(_items.GetValueOrDefault(t.Id), t)))
                throw new InvalidOperationException("Refresh and select only current TODO cards from one project.");
            var changes = items.Select(t => t.Plan(route).Edit(t.Title, t.Description, priority, t.Model,
                t.Effort, t.Instructions)).ToArray();
            _store.Save(changes);
            foreach (var item in changes) _items[item.Id] = item;
            Publish();
            Dispatch();
        }
    }

    private void ValidateDependencies(IReadOnlyList<WorkItem> drafts)
    {
        var proposed = drafts.ToDictionary(t => t.Id);
        var complete = new HashSet<WorkItemId>();
        var visiting = new HashSet<WorkItemId>();
        foreach (var item in drafts) Visit(item);

        void Visit(WorkItem item)
        {
            if (complete.Contains(item.Id)) return;
            if (!visiting.Add(item.Id)) throw new ArgumentException("Dependencies form a cycle.");
            foreach (var id in item.Dependencies)
            {
                var other = proposed.GetValueOrDefault(id) ?? _items.GetValueOrDefault(id);
                if (other == null || other.ProjectId != item.ProjectId)
                    throw new ArgumentException("Dependencies must belong to this project.");
                Visit(other);
            }
            visiting.Remove(item.Id);
            complete.Add(item.Id);
        }
    }

    private bool Ready(WorkItem item) =>
        item.Dependencies.All(id => _items.TryGetValue(id, out var task) && task.Stage == Stage.Done);

    /// <inheritdoc/>
    public void Move(WorkItemId id, bool up)
    {
        lock (_gate)
        {
            var item = _items[id];
            if (item.Stage != Stage.Todo) throw new InvalidOperationException("Only TODO tasks can move.");
            var band = Tasks(item.ProjectId).Where(t => t.Stage == Stage.Todo && t.Priority == item.Priority).ToArray();
            var index = Array.IndexOf(band, item) + (up ? -1 : 1);
            if (index < 0 || index >= band.Length) return;
            MoveTo(id, band[index].Id);
        }
    }

    /// <inheritdoc/>
    public void MoveTo(WorkItemId id, WorkItemId target)
    {
        lock (_gate)
        {
            var item = _items[id];
            var destination = _items[target];
            if (item.ProjectId != destination.ProjectId || item.Priority != destination.Priority ||
                item.Stage != Stage.Todo || destination.Stage != Stage.Todo)
                throw new InvalidOperationException("Move cards within the same project and TODO priority.");
            if (id == target) return;
            var band = Tasks(item.ProjectId).Where(t => t.Stage == Stage.Todo && t.Priority == item.Priority).ToList();
            var positions = band.Select(t => t.Position).ToArray();
            var index = band.IndexOf(destination);
            band.Remove(item);
            band.Insert(index, item);
            var changes = band.Select((t, i) => t.Place(positions[i])).Where(t => t != _items[t.Id]).ToArray();
            _store.Save(changes);
            foreach (var task in changes) _items[task.Id] = task;
            Publish();
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<WorkItem> Search(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var phrase = text.Trim();
        var history = _store.SearchHistory(phrase);
        lock (_gate)
            return _items.Values.Where(t => history.Contains(t.Id) ||
                string.Join(" ", _projects[t.ProjectId].Name, t.Title, t.Description, t.Instructions, t.Result,
                    t.Priority, t.Stage, t.Block).Contains(phrase, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.CreatedAt).ToArray();
    }

    /// <inheritdoc/>
    public void Delete(WorkItemId id)
    {
        lock (_gate)
        {
            using var batch = GroupChanges();
            RequireIdle(_items[id]);
            if (_items.Values.Any(t => t.Dependencies.Contains(id)))
                throw new InvalidOperationException("Remove the links to this prerequisite before deleting it.");
            _store.Delete(_items[id]);
            _items.Remove(id);
            Publish();
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public void Accept(WorkItemId id)
    {
        lock (_gate)
        {
            using var batch = GroupChanges();
            var item = _items[id];
            RequireIdle(item);
            Commit(item.Accept(), "Accepted");
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public void Reopen(WorkItemId id)
    {
        lock (_gate)
        {
            RequireIdle(_items[id]);
            if (_active.Keys.Any(key => _items[key].Dependencies.Contains(id)))
                throw new InvalidOperationException("Wait for dependent tasks to finish before reopening.");
            Commit(_items[id].Reopen(), "Reopened for review");
        }
    }

    /// <inheritdoc/>
    public void RequestChanges(WorkItem review, string message, IReadOnlyList<TaskAttachment>? files = null)
    {
        ArgumentNullException.ThrowIfNull(review);
        lock (_gate)
        {
            if (!ReferenceEquals(_items[review.Id], review))
                throw new InvalidOperationException("The reviewed result has changed.");
            if (!Ready(review)) throw new InvalidOperationException("Finish the prerequisite tasks first.");
            if (_closing || Busy(review))
                throw new InvalidOperationException("Wait for the running task in this project to finish.");
            var started = review.RequestChanges(message, files);
            BeginAttempt(started, started.FollowUp!, "Follow-up");
        }
    }

    /// <inheritdoc/>
    public void Schedule(bool enabled)
    {
        lock (_gate)
        {
            _running = enabled;
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public void Start(WorkItemId id, bool fresh = false)
    {
        lock (_gate)
        {
            var item = _items[id];
            if (!Ready(item)) throw new InvalidOperationException("Finish the prerequisite tasks first.");
            if (_closing || Busy(item) || !item.CanRun)
                throw new InvalidOperationException("The project is busy or this task cannot be started.");
            Launch(item, fresh);
        }
    }

    /// <inheritdoc/>
    public void Stop(WorkItemId id)
    {
        lock (_gate)
        {
            if (_active.TryGetValue(id, out var session)) session.Cancel();
        }
    }

    /// <inheritdoc/>
    public void Respond(WorkItem prompt, HumanReply answer)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(answer);
        lock (_gate)
        {
            if (!ReferenceEquals(_items[prompt.Id], prompt) || !_active.TryGetValue(prompt.Id, out var session)
                || !session.Waiting)
                throw new InvalidOperationException("This request is no longer active.");
            if (prompt.Block != answer.Kind)
                throw new ArgumentException("The response does not match the outstanding request.");
            Commit(prompt.Resume(), answer.Text, "You");
            session.Deliver(answer);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Task[] workers;
        lock (_gate)
        {
            _closing = true;
            _reset?.Dispose();
            _running = false;
            workers = _active.Values.Select(s => s.Worker).ToArray();
            foreach (var session in _active.Values.ToArray()) session.Cancel();
        }
        await Task.WhenAll(workers).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<ReleasePlan> ReleaseAsync(ProjectId id, ReleaseBump bump, ReleasePlan? confirmed,
        CancellationToken token)
    {
        Project project;
        lock (_gate)
        {
            project = _projects[id];
            if (_running && !project.QueuePaused || _active.Keys.Any(key => _items[key].ProjectId == id))
                throw new InvalidOperationException("Pause this project and finish active work first.");
            if (_items.Values.Any(t => t.ProjectId == id && t.Stage == Stage.Review))
                throw new InvalidOperationException("Finish pending reviews before preparing a local release.");
            if (!_gitBusy.Add(id)) throw new InvalidOperationException("Git is busy.");
        }
        try { return await _git.ReleaseAsync(project, bump, confirmed, token).ConfigureAwait(false); }
        finally
        {
            lock (_gate)
            {
                _gitBusy.Remove(id);
                Dispatch();
            }
        }
    }

    /// <inheritdoc/>
    public async Task<GitReview> GitAsync(WorkItem item, GitAction action, GitReview? expected,
        CancellationToken token)
    {
        Project project;
        WorkItem[] prerequisites;
        GitReview? merged = null;
        var accept = action == GitAction.MergeAndAccept;
        if (accept) action = GitAction.Merge;
        lock (_gate)
        {
            project = _projects[item.ProjectId];
            prerequisites = action is GitAction.Merge or GitAction.CheckMerge ? Dependencies(item) : [];
            if (!ReferenceEquals(_items[item.Id], item) || _active.ContainsKey(item.Id) ||
                action != GitAction.Inspect && (!item.Isolated ||
                    item.Stage != Stage.Review && !(item.Stage == Stage.Done &&
                        action is GitAction.Cleanup or GitAction.PullStatus)))
                throw new InvalidOperationException("Review a finished isolated task before changing Git.");
            if (action is GitAction.Merge or GitAction.CheckMerge &&
                _active.Keys.Any(id => _items[id].ProjectId == project.Id))
                throw new InvalidOperationException("Wait for active tasks to finish before merging.");
            if (!_gitBusy.Add(project.Id)) throw new InvalidOperationException("Git is busy.");
        }
        try
        {
            if (prerequisites.Length > 0)
                await _git.CheckDependenciesAsync(project, null, prerequisites, token).ConfigureAwait(false);
            var result = await _git.GitAsync(project, item, action, expected, token).ConfigureAwait(false);
            if (!accept || result.HasConflicts) return result;
            if (expected == null || !result.CanCleanup || result.Commit != expected.Commit ||
                result.Target != expected.Target)
                throw new InvalidOperationException("Verify the merged branch before accepting this task.");
            merged = result;
            return result;
        }
        finally
        {
            lock (_gate)
            {
                using var batch = GroupChanges();
                _gitBusy.Remove(project.Id);
                try
                {
                    if (merged != null)
                    {
                        if (!ReferenceEquals(_items[item.Id], item))
                            throw new InvalidOperationException("Review changed.");
                        Commit(item.Accept(), $"Merged {merged.Commit} into {merged.Target} and accepted.");
                    }
                }
                finally { Dispatch(); }
            }
        }
    }

    private WorkItem[] Dependencies(WorkItem item)
    {
        if (!Ready(item)) throw new InvalidOperationException("Finish the prerequisite tasks first.");
        return item.Dependencies.Select(id => _items[id]).ToArray();
    }

    private bool Busy(WorkItem candidate)
    {
        var project = _projects[candidate.ProjectId];
        if (_gitBusy.Contains(project.Id)) return true;
        var active = _active.Keys.Select(id => _items[id]).Where(t => t.ProjectId == project.Id).ToArray();
        if (active.Length == 0) return false;
        if (candidate.Roadmap.Length > 0 && active.Any(t => t.Roadmap.Equals(candidate.Roadmap,
            StringComparison.OrdinalIgnoreCase))) return true;
        var isolated = candidate.Attempt == 0 ? project.UseWorktrees : candidate.Isolated;
        return !isolated || !project.UseWorktrees || active.Length >= project.MaxConcurrency ||
            active.Any(t => !t.Isolated);
    }

    private void ScheduleReset()
    {
        _reset?.Dispose();
        var now = DateTimeOffset.UtcNow;
        var until = _limits.Where(w => w.UsedPercent >= EXHAUSTED && w.Resets > now)
            .Select(w => w.Resets).Max();
        if (until == null || _closing) return;
        var delay = until.Value - now;
        _reset = new Timer(_ =>
        {
            lock (_gate)
            {
                if (_closing) return;
                ScheduleReset();
                Dispatch();
            }
        }, null, delay > _day ? _day : delay, Timeout.InfiniteTimeSpan);
    }

    private void Dispatch()
    {
        using var batch = GroupChanges();
        if (!_running || _closing) return;
        if (_limits.Any(w => w.UsedPercent >= EXHAUSTED && w.Resets > DateTimeOffset.UtcNow)) return;
        foreach (var project in _projects.Values)
        {
            if (project.QueuePaused || _gitBusy.Contains(project.Id)) continue;
            var slots = project.MaxConcurrency - _active.Keys.Count(id => _items[id].ProjectId == project.Id);
            if (slots <= 0) continue;
            var tasks = OrderedTasks(_items.Values, project.Id);
            if (project.WaitForReview && tasks.Any(t => t.Stage == Stage.Review)) continue;
            foreach (var next in tasks.Where(t => t.Stage == Stage.Todo && Ready(t)))
            {
                if (Busy(next)) continue;
                Launch(next);
                if (--slots == 0) break;
            }
        }
    }

    private void Launch(WorkItem item, bool fresh = false)
    {
        var project = _projects[item.ProjectId];
        BeginAttempt(item.Start(fresh, project.UseWorktrees, project.BranchPattern), "Started", "Board",
            !fresh && item.Stage == Stage.Blocked);
    }

    private void BeginAttempt(WorkItem started, string message, string source, bool resume = false)
    {
        var project = _projects[started.ProjectId];
        var dependencies = Dependencies(started);
        Commit(started, message, source);
        var session = new Session { Resume = resume };
        _active.Add(started.Id, session);
        session.Worker = Task.Run(() => ExecuteAsync(project, started, session, dependencies));
    }

    private async Task ExecuteAsync(Project project, WorkItem item, Session session, WorkItem[] dependencies)
    {
        var id = item.Id;
        var sourceProject = project;
        var token = session.Token;
        var usage = new UsageCounter();
        var delivered = false;
        var merged = false;
        string? result = null;
        Exception? failure = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (_probe != null)
            {
                var findings = await _probe.InspectAsync(project with { UseWorktrees = item.Isolated }, token);
                foreach (var issue in findings.Where(f => f.Warning || f.Blocks))
                    Record("Preflight", $"{issue.Name} · {issue.Detail}");
                if (findings.FirstOrDefault(f => f.Blocks) is { } stop)
                    throw new InvalidOperationException($"{stop.Name} · {stop.Detail}");
                Record("Preflight", "Required environment checks passed.");
            }
            if (!_repositories.Exists(project.Path)) throw new DirectoryNotFoundException(project.Path.Value);
            if (dependencies.Length > 0)
                await _git.CheckDependenciesAsync(project, item, dependencies, token);
            if (item.Isolated)
            {
                var workspace = await _git.PrepareAsync(project, item, token);
                if (dependencies.Length > 0 && item.BaseRevision != null)
                    await _git.CheckDependenciesAsync(project, item, dependencies, token);
                project = project with { Path = workspace.Path };
                lock (_gate)
                {
                    RequireCurrent(id, session);
                    if (item.BaseRevision == null)
                    {
                        item = item.RecordBase(workspace.Revision);
                        Commit(item, $"Worktree {workspace.Path} on {item.Branch}");
                    }
                }
            }
            void Record(string source, string text, EventContext? context = null)
            {
                lock (_gate)
                {
                    RequireCurrent(id, session);
                    _store.Save([], Event(_items[id], source, text, context));
                    if (source == "Agent") session.LastMessage = text;
                    session.Touch();
                    if (context?.Total != null && project.Policy.TokenBudget > 0)
                    {
                        usage.Add(context);
                        if (usage.Total >= project.Policy.TokenBudget)
                        {
                            session.BudgetReached = true;
                            session.Cancel();
                        }
                    }
                    Interlocked.Increment(ref _revision);
                }
            }

            if (project.Policy.RouteModels && _catalog != null && item.Model == "" && item.Effort == "" &&
                project.Model == "" && project.Effort == "")
            {
                var choices = await _catalog.ListAsync(token);
                var complex = item.Dependencies.Length > 0 || item.Workflow != null ||
                    item.Description.Length >= DETAILED_TASK;
                var model = complex ? choices.FirstOrDefault(m => m.IsDefault) :
                    choices.FirstOrDefault(m => m.Id.Contains("mini", StringComparison.OrdinalIgnoreCase));
                model ??= choices.FirstOrDefault(m => m.IsDefault);
                if (model != null)
                {
                    var effort = complex ? "high" : "low";
                    project = project with { Model = model.Id, Effort = model.Efforts.Contains(effort)
                        ? effort : model.DefaultEffort };
                    Record("Routing", $"{project.Model} · {project.Effort}");
                }
            }
            var notes = await ContextAsync(project, item.Title + " " + item.Description, token);
            if (notes.Length > 0)
                project = project with { Instructions = (project.Instructions + "\n\n" + notes).Trim() };
            var attempt = new Attempt(project, item, thread =>
            {
                lock (_gate)
                {
                    RequireCurrent(id, session);
                    Commit(_items[id].Attach(thread), $"Thread {thread}");
                }
            }, (source, text) => Record(source, text), (kind, message) =>
            {
                lock (_gate)
                {
                    RequireCurrent(id, session);
                    var waiting = _items[id].Wait(kind, message);
                    Commit(waiting, message, "Request");
                    return session.WaitAsync();
                }
            })
            {
                Progress = Record,
                Limits = windows =>
                {
                    lock (_gate)
                    {
                        RequireCurrent(id, session);
                        _limits = windows.ToImmutableArray();
                        ScheduleReset();
                        Interlocked.Increment(ref _revision);
                    }
                }
            };
            if (item.Workflow != null && item.Isolated && !item.FullAccess && item.Attachments.IsEmpty)
            {
                session.Fingerprint = () => _git.FingerprintAsync(project.Path, token);
                if (session.Resume)
                {
                    var previous = _store.Checkpoints(id, item.Attempt - 1);
                    if (previous.LastOrDefault()?.Checkout is { } saved && saved == await session.Fingerprint())
                        session.Completed = new(previous);
                }
            }
            session.Watch(project.Policy.IdleLimit);
            result = await new WorkflowRunner(_agent, _verifier, attempt, session).ExecuteAsync(token);
            if (sourceProject.Policy.AutoCommit && item.Isolated && item.Attempt == 1 && !attempt.ReadOnly)
            {
                var ready = item.Complete(result);
                var snapshot = await _git.GitAsync(sourceProject, ready, GitAction.Inspect, null, token);
                if (snapshot.Commit != item.BaseRevision || snapshot.Files.Count == 0 ||
                    snapshot.Files.Any(file => !file.CanAutoCommit &&
                        !(sourceProject.Policy.AllowNewSource && file.NewSource)))
                    Record("Delivery", "Auto-commit skipped. Inspect all pending files manually.");
                else
                {
                    var updated = await _git.GitAsync(sourceProject, ready, GitAction.Commit, snapshot, token);
                    Record("Delivery", $"Created local commit {updated.Commit}.");
                    if (sourceProject.Policy.AutoMerge && !sourceProject.ReviewWithCodex && !item.FullAccess &&
                        updated.TargetCommit == item.BaseRevision &&
                        updated.Files.Count == snapshot.Files.Count && updated.Files.Count <= AUTO_FILES &&
                        updated.Diff.Length <= AUTO_SIZE && updated.Files.All(f => !f.Pending && f.UnderSource &&
                            snapshot.Files.Any(s => s.Path == f.Path && s.Patch == f.Patch)))
                    {
                        lock (_gate)
                        {
                            RequireCurrent(id, session);
                            if (sourceProject != _projects[sourceProject.Id] || !_gitBusy.Add(sourceProject.Id))
                                throw new InvalidOperationException("Delivery settings changed or Git is busy.");
                        }
                        try
                        {
                            if (dependencies.Length > 0)
                                await _git.CheckDependenciesAsync(sourceProject, null, dependencies, token);
                            var after = await _git.GitAsync(sourceProject, ready, GitAction.Merge, updated, token);
                            if (!after.CanCleanup || after.TargetCommit != updated.Commit || after.HasConflicts)
                                throw new InvalidOperationException("Inspect the project branch before continuing.");
                            merged = true;
                            Record("Delivery", $"Merged {updated.Commit}. To undo after inspecting Git, run " +
                                $"git revert {updated.Commit} on {after.Target}.");
                            await _verifier.VerifyAsync(sourceProject, (s, text) => Record(s, text), token);
                            var checkedState = await _git.GitAsync(sourceProject, ready, GitAction.Inspect, null, token);
                            if (!checkedState.Matches(after))
                                throw new InvalidOperationException("The merged revision changed during verification.");
                            delivered = true;
                            if (sourceProject.Policy.CleanMerged)
                            {
                                try { await _git.GitAsync(sourceProject, ready, GitAction.Cleanup, after, token); }
                                catch (Exception ex) when (ex is IOException or InvalidOperationException)
                                {
                                    Record("Delivery", $"Retained worktree. {ex.Message}");
                                }
                            }
                        }
                        finally { lock (_gate) _gitBusy.Remove(sourceProject.Id); }
                    }
                }
            }
        }
        catch (Exception error)
        {
            failure = error;
        }

        // Publish the terminal state and release the slot together, so an immediate retry is valid.
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (session.Waiting || result == null && failure == null)
                failure ??= new InvalidOperationException("The agent ended without resolving its request.");
            _active.Remove(id);
            session.Dispose();
            if (merged && !delivered)
            {
                var paused = _projects[sourceProject.Id] with { QueuePaused = true };
                _store.Save(paused);
                _projects[paused.Id] = paused;
                Commit(_items[id].Complete(result!), "Post-merge verification stopped. Project paused. " +
                    "Inspect the delivery log and merged revision before resuming. " + failure?.Message, "Delivery");
            }
            else if (delivered) Commit(_items[id].Complete(result!).Accept(), "Merged and verified.", "Delivery");
            else if (token.IsCancellationRequested) Fail(_items[id], Block.Interrupted,
                session.BudgetReached ? "Reported token budget reached." : "Execution stopped.");
            else if (failure != null)
            {
                _logger.LogWarning(failure, "Attempt failed for {TaskId}", id);
                var detail = string.IsNullOrWhiteSpace(failure.Message) ? failure.GetType().Name : failure.Message;
                Fail(_items[id], failure is TurnFailedException ? Block.Failure : Block.Technical, detail);
            }
            else Commit(_items[id].Complete(result!), "Ready for review");
            Dispatch();
        }
    }

    private void Fail(WorkItem item, Block kind, string reason) =>
        Commit(item.Fail(kind, reason), reason);

    private void RequireCurrent(WorkItemId id, Session session)
    {
        if (!_active.TryGetValue(id, out var current) || current != session)
            throw new InvalidOperationException("This attempt has ended.");
        session.Token.ThrowIfCancellationRequested();
    }

    private void RequireIdle(WorkItem item)
    {
        if (_gitBusy.Contains(item.ProjectId)) throw new InvalidOperationException("Wait for Git to finish.");
        if (_active.ContainsKey(item.Id)) throw new InvalidOperationException("Stop this session first.");
    }

    private void Commit(WorkItem item, string message, string source = "Board")
    {
        _store.Save([item], Event(item, source, message));
        _items[item.Id] = item;
        Publish();
    }

    private static Entry Event(WorkItem item, string source, string text, EventContext? context = null) =>
        new() { WorkItemId = item.Id, Attempt = item.Attempt, Source = source, Text = text, Context = context };

    private BoardSnapshot Capture(long version) => new(version,
        _projects.Values.OrderBy(project => project.Name).ToImmutableArray(), _items.Values.ToImmutableArray());

    private PublicationScope GroupChanges()
    {
        _publicationDepth++;
        return new PublicationScope(EndGroup);
    }

    private void EndGroup()
    {
        if (--_publicationDepth == 0 && _publicationPending) Publish();
    }

    private void Publish()
    {
        // A completion can immediately start its successor. Readers must not see an idle gap between them.
        _publicationPending = _publicationDepth != 0;
        if (_publicationPending) return;
        // The writer holds the board gate. Only expose state after its transaction succeeded.
        _published = Capture(_published.Version + 1);
        Interlocked.Increment(ref _revision);
    }

    /// <inheritdoc/>
    public IReadOnlyList<WorkItem> Snapshot() => _published.Tasks;

    public long StateRevision => _published.Version;
    public IReadOnlyList<RateWindow> Limits => _limits;
    public long Revision => Interlocked.Read(ref _revision);
    public bool Running => _running;

    private const int AUTO_FILES = 5;
    private const int AUTO_SIZE = 32000;
    private const int DETAILED_TASK = 800;
    private const int EXHAUSTED = 100;
    private static readonly TimeSpan _day = TimeSpan.FromDays(1);
    private Timer? _reset;
    private readonly HashSet<ProjectId> _gitBusy = [];
    private readonly IModelCatalog? _catalog;
    private readonly IEnvironmentProbe? _probe;
    private readonly IVerifier _verifier;
    private readonly IGitWorkspace _git;
    private readonly IRepositoryProbe _repositories;
    private readonly Lock _gate = new();
    private readonly IBoardStore _store;
    private readonly ICodingAgent _agent;
    private readonly ILogger<Board> _logger;
    private readonly Dictionary<ProjectId, Project> _projects;
    private readonly Dictionary<WorkItemId, WorkItem> _items;
    private readonly Dictionary<WorkItemId, Session> _active = [];
    private int _publicationDepth;
    private bool _publicationPending;
    private volatile BoardSnapshot _published;
    private volatile IReadOnlyList<RateWindow> _limits = [];
    private long _revision;
    private volatile bool _running;
    private bool _closing;
}
