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
    /// <param name="delivery">
    /// Automatic commit and merge verification.
    /// </param>
    /// <param name="execution">
    /// Attempt preparation and workflow execution.
    /// </param>
    /// <param name="responses">
    /// Typed planning responses.
    /// </param>
    /// <param name="probe">
    /// Optional host preflight for interactive desktop sessions.
    /// </param>
    public Board(IBoardStore store, ICodingAgent agent, ILogger<Board> logger, IRepositoryProbe repositories,
        IGitWorkspace git, IAutomaticDelivery delivery, IAttemptExecution execution,
        IAgentResponses responses,
        IEnvironmentProbe? probe = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(repositories);
        ArgumentNullException.ThrowIfNull(git);
        ArgumentNullException.ThrowIfNull(execution);
        _execution = execution;
        ArgumentNullException.ThrowIfNull(responses);
        _responses = responses;
        _probe = probe;
        _git = git;
        ArgumentNullException.ThrowIfNull(delivery);
        _delivery = delivery;
        _repositories = repositories;
        _store = store;
        _agent = agent;
        _logger = logger;
        _projects = store.Projects().ToDictionary(p => p.Id);
        foreach (var project in _projects.Values) project.ValidateScheduling();
        _items = store.Tasks().ToDictionary(t => t.Id);
        foreach (var entry in store.UsageSince(DateTime.Today.AddDays(-TokenUsageService.Lookback).ToUniversalTime())) Account(entry);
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
        return _published.ForProject(project);
    }

    /// <inheritdoc/>
    public IReadOnlyList<Entry> History(WorkItemId id, long after = 0, int limit = int.MaxValue) =>
        _store.History(id, after, limit);

    /// <inheritdoc/>
    public IReadOnlyList<Entry> ReportEvents(WorkItemId id, int attempt, int limit) =>
        _store.ReportEvents(id, attempt, limit);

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
            if ((!project.UseWorktrees || project.Policy.AutoCommit || project.Policy.AutoMerge) &&
                _items.Values.Any(t => t.ProjectId == project.Id && t.Stage == Stage.Todo &&
                    t.Roadmap.StartsWith("Experiment / ", StringComparison.Ordinal)))
                throw new InvalidOperationException("Keep worktrees and manual delivery until all variants have started.");
            var previous = _projects.GetValueOrDefault(project.Id);
            if (original != null && (previous == null || WithRuntimeState(original, previous) != previous))
                throw new InvalidOperationException("Project settings changed. Reopen the editor before saving.");
            if (previous != null && project.Path != previous.Path &&
                _items.Values.Any(t => t.ProjectId == project.Id))
                throw new InvalidOperationException("Create a new project for a different repository.");
            SaveProject(previous == null ? project : WithRuntimeState(project, previous));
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

    private static Project WithRuntimeState(Project project, Project current) =>
        WithHistory(project, current) with { QueuePaused = current.QueuePaused };

    private void SaveProject(Project project)
    {
        _store.Save(project);
        _projects[project.Id] = project;
        Publish();
        Dispatch();
    }

    /// <inheritdoc/>
    public void Save(WorkItem draft) => SaveTask(null, draft);

    /// <inheritdoc/>
    public void EditTask(WorkItem original, WorkItem draft)
    {
        ArgumentNullException.ThrowIfNull(original);
        SaveTask(original, draft);
    }

    private void SaveTask(WorkItem? original, WorkItem draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (!_projects.TryGetValue(draft.ProjectId, out var owner))
                throw new ArgumentException("Select a project.");
            var current = _items.GetValueOrDefault(draft.Id);
            if (!ReferenceEquals(current, original) || original == null && draft.Position != 0)
                throw new InvalidOperationException("The task changed or was deleted. Reopen it before saving.");
            TaskDependencies.Validate([draft], _items);
            if (draft.FullAccess && (current?.FullAccess != true || current.Workflow != draft.Workflow) &&
                owner.Policy.FullAccessRestriction(draft.Workflow) is { } reason)
                throw new InvalidOperationException(reason);
            if (current != null)
            {
                RequireIdle(current);
                RequireMutableSelection(current.Id);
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
    public void SetFullAccess(WorkItem expected, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(expected);
        lock (_gate)
        {
            if (_closing || !ReferenceEquals(_items.GetValueOrDefault(expected.Id), expected))
                throw new InvalidOperationException("The task changed. Review it before changing access.");
            RequireIdle(expected);
            RequireMutableSelection(expected.Id);
            var project = _projects[expected.ProjectId];
            if (enabled && project.Policy.FullAccessRestriction(expected.Workflow) is { } reason)
                throw new InvalidOperationException(reason);
            if (expected.FullAccess == enabled) return;
            Commit(expected.WithFullAccess(enabled), enabled ? "Full access granted" : "Full access revoked");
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
        IReadOnlyList<WorkItem>? tasks = null) =>
        (await ComposeContextAsync(project, goal, token, tasks).ConfigureAwait(false)).Prompt;

    private async Task<(string Prompt, string Stable)> ComposeContextAsync(Project project, string goal,
        CancellationToken token, IReadOnlyList<WorkItem>? tasks = null)
    {
        token.ThrowIfCancellationRequested();
        var policy = project.Policy;
        string[] paths = [];
        if (policy.IncludeMap || policy.IncludeSymbols)
            paths = await _git.IndexAsync(project.Path, token).ConfigureAwait(false);
        var outcomes = policy.Knowledge.ShareSummaries
            ? ProjectContext.Outcomes(tasks ??= Tasks(project.Id), goal) : "";
        var examples = "";
        if (policy.LearnCorrections)
        {
            var corrections = (tasks ?? Tasks(project.Id)).Where(t => t.Stage == Stage.Done && t.FollowUp != null)
                .OrderByDescending(t => t.CompletedAt).Select(t => (t.Title, t.FollowUp!));
            examples = ProjectContext.Examples(corrections, goal);
        }
        var symbols = policy.IncludeSymbols
            ? await Task.Run(() => SourceMap.Describe(project.Path.Value, paths, goal, token), token)
            : "";
        var context = ProjectContext.Compose(project, goal, paths);
        var prompt = (context + outcomes + symbols + examples).Trim();
        // The post-stage Git fingerprint already covers changes to tracked paths and declarations.
        var stable = policy.IncludeMap || policy.IncludeSymbols
            ? (ProjectContext.Compose(project, goal, []) + outcomes + examples).Trim() : prompt;
        return (prompt, stable);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProposedTask>> PlanAsync(ProjectId project, string goal, CancellationToken token)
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
        var guidance = target.Guidance();
        if (guidance.Length > 0) prompt += Environment.NewLine + guidance;
        if (context.Length > 0) prompt += Environment.NewLine + context;
        return _responses.ReadPlan(await _agent.ExecuteAsync(Attempt.Analysis(target, prompt), token));
    }

    /// <inheritdoc/>
    public void EnqueuePlan(IReadOnlyList<WorkItem> drafts, bool requireIdle = false)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (requireIdle && _running) throw new InvalidOperationException("Pause scheduling first.");
            if (drafts.Count == 0 || drafts.Any(t => t.ProjectId != drafts[0].ProjectId || t.Attempt != 0 ||
                    t.FullAccess || t.Stage != Stage.Todo || _items.ContainsKey(t.Id)) ||
                !_projects.ContainsKey(drafts[0].ProjectId))
                throw new ArgumentException("A plan requires new tasks for one registered project.");
            TaskDependencies.Validate(drafts, _items);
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
            foreach (var item in items) RequireMutableSelection(item.Id);
            var changes = items.Select(t => t.Plan(route).Edit(t.Title, t.Description, priority, t.Model,
                t.Effort, t.Instructions)).ToArray();
            _store.Save(changes);
            foreach (var item in changes) _items[item.Id] = item;
            Publish();
            Dispatch();
        }
    }

    private bool Ready(WorkItem item) => QueuePolicy.Ready(item, _items);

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
            foreach (var task in changes) RequireMutableSelection(task.Id);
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
            RequireMutableSelection(id);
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
            if (enabled && _planExecution.Current != null)
            {
                if (_active.Count != 0 || _running)
                    throw new InvalidOperationException("Pause the plan and wait for active tasks first.");
                _planExecution.End();
            }
            if (enabled) DispatchError = "";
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

    private async Task ExecuteAsync(Project project, WorkItem item, Session session, WorkItem[] dependencies,
        PlanRun? scope)
    {
        var id = item.Id;
        var sourceProject = project;
        var token = session.Token;
        var usage = new UsageCounter();
        var delivery = DeliveryOutcome.Review;
        var reserved = false;
        string? result = null;
        Exception? failure = null;
        try
        {
            var prepared = await _execution.PrepareAsync(project, item, dependencies,
                (source, text) => Record(source, text), token);
            project = prepared.Project;
            if (prepared.Revision != null && item.BaseRevision == null)
            {
                lock (_gate)
                {
                    RequireCurrent(id, session);
                    item = item.RecordBase(prepared.Revision);
                    Commit(item, $"Worktree {project.Path} on {item.Branch}");
                }
            }

            void Record(string source, string text, EventContext? context = null)
            {
                Entry entry;
                lock (_gate)
                {
                    RequireCurrent(id, session);
                    if (source == "Agent") session.LastMessage = text;
                    session.Touch();
                    if (context?.Total != null)
                    {
                        var delta = usage.Add(context);
                        entry = Event(_items[id], source, text, context with { Delta = delta });
                        if (scope != null) CountPlanUsage(id, delta, entry);
                        else _store.Save([], entry);
                        Account(entry);
                        if (project.Policy.TokenBudget > 0 && usage.Total >= project.Policy.TokenBudget)
                        {
                            session.BudgetReached = true;
                            session.Cancel();
                        }
                        Interlocked.Increment(ref _revision);
                        return;
                    }
                    entry = Event(_items[id], source, text, context);
                }
                // The worker owns the active card until this callback returns. Ordinary output
                // can wait for SQLite without holding up Stop or another project's scheduler.
                _store.Save([], entry);
                Interlocked.Increment(ref _revision);
            }

            var (notes, stable) = await ComposeContextAsync(project, item.Title + " " + item.Description, token);
            var instructions = project.Instructions;
            string WithNotes(string text) => text.Length == 0 ? instructions : (instructions + "\n\n" + text).Trim();
            project = project with { Instructions = WithNotes(notes) };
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
                CheckpointInstructions = WithNotes(stable),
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
            result = await _execution.ExecuteAsync(attempt, session, token);
            if (scope?.Mode != PlanMode.Supervised && !attempt.ReadOnly && sourceProject.Policy.AutoCommit)
            {
                delivery = await _delivery.DeliverAsync(sourceProject, item.Complete(result), dependencies,
                    ReserveGit, attempt.Log, token);
            }
        }
        catch (Exception error)
        {
            failure = error;
        }

        void ReserveGit()
        {
            lock (_gate)
            {
                RequireCurrent(id, session);
                var current = _projects[sourceProject.Id];
                var expected = WithRuntimeState(sourceProject, current) with { Name = current.Name };
                if (expected != current) throw new InvalidOperationException("Delivery settings changed.");
                if (!_gitBusy.Add(sourceProject.Id)) throw new InvalidOperationException("Git is busy.");
                reserved = true;
            }
        }

        // Publish the terminal state and release the slot together, so an immediate retry is valid.
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (session.Waiting || result == null && failure == null)
                failure ??= new InvalidOperationException("The agent ended without resolving its request.");
            try
            {
                FinishAttempt();
            }
            catch (Exception error)
            {
                _running = false;
                RecoverCompletion(_items[id], error);
            }
            finally
            {
                _active.Remove(id);
                _planExecution.Detach(id);
                session.Dispose();
                if (reserved) _gitBusy.Remove(sourceProject.Id);
            }
            Dispatch();
        }

        void FinishAttempt()
        {
            var budgetReached = session.BudgetReached;
            if (_planExecution.Owns(id) && _planExecution.Current != null)
                UpdateRun(_planExecution.Current.Note($"{item.Title} · attempt {item.Attempt} · " +
                    (token.IsCancellationRequested ? "stopped" : failure != null ? "failed" : "finished")));
            var completion = AttemptCompletion.Decide(_items[id], delivery, result, failure,
                token.IsCancellationRequested, budgetReached, session.IdleExpired);
            if (failure != null && !token.IsCancellationRequested)
                _logger.LogWarning(failure, "Attempt failed for {TaskId}", id);
            if (completion.Pause)
            {
                var paused = _projects[sourceProject.Id] with { QueuePaused = true };
                _store.Save(paused);
                _projects[paused.Id] = paused;
            }
            var outcome = delivery.Accepted ? new EventContext
            {
                Kind = EventKind.AutomaticDelivery, ThreadId = item.ThreadId ?? "", TurnId = "",
                CleanupWarning = delivery.CleanupWarning
            } : null;
            Commit(completion.Card, completion.Message, completion.Source, outcome);
        }
    }

    private void RecoverCompletion(WorkItem current, Exception error)
    {
        _logger.LogError(error, "Unable to finalize {TaskId}. Scheduling paused.", current.Id);
        const string message = "Could not save completion. Scheduling paused. Inspect the checkout and Git before retrying.";
        var interrupted = current.Fail(Block.Interrupted, message);
        try { Commit(interrupted, message); }
        catch (Exception storageError)
        {
            // The on-disk running card will also be recovered on the next startup.
            _logger.LogError(storageError, "Recovery of {TaskId} is in memory only.", current.Id);
            _items[current.Id] = interrupted;
            Publish();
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

    private void Commit(WorkItem item, string message, string source = "Board", EventContext? context = null)
    {
        _store.Save([item], Event(item, source, message, context));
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
    public string DispatchError { get; private set; } = "";
    public bool Running => _running;

    private const int EXHAUSTED = 100;
    private static readonly TimeSpan _day = TimeSpan.FromDays(1);
    private Timer? _reset;
    private readonly HashSet<ProjectId> _gitBusy = [];
    private readonly IAttemptExecution _execution;
    private readonly IAgentResponses _responses;
    private readonly IEnvironmentProbe? _probe;
    private readonly IAutomaticDelivery _delivery;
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
