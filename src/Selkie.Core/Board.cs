using Microsoft.Extensions.Logging;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Serializes board transitions and dispatches at most one live session per repository.
/// </summary>
public sealed class Board : IBoard, IAsyncDisposable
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
    public Board(IBoardStore store, ICodingAgent agent, ILogger<Board> logger, IRepositoryProbe repositories)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(repositories);
        this.repositories = repositories;
        this.store = store;
        this.agent = agent;
        this.logger = logger;
        projects = store.Projects().ToDictionary(p => p.Id);
        items = store.Tasks().ToDictionary(t => t.Id);
        foreach (var task in items.Values.ToArray())
            if (task.Stage == Stage.InProgress || task.AwaitingInput)
                Fail(task, Block.Interrupted, "Session interrupted. Retry to resume the saved thread.");
    }

    /// <inheritdoc/>
    public IReadOnlyList<Project> Projects()
    {
        lock (gate) return projects.Values.OrderBy(p => p.Name).ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<WorkItem> Tasks(ProjectId project)
    {
        lock (gate) return items.Values.Where(t => t.ProjectId == project).OrderBy(t => t.Stage)
            .ThenByDescending(t => t.Priority).ThenBy(t => t.Position).ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<Entry> History(WorkItemId id, long after = 0) => store.History(id, after);

    /// <inheritdoc/>
    public void Save(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (!repositories.Exists(project.Path))
            throw new ArgumentException("Select the root directory of a local Git repository.");
        lock (gate)
        {
            if (projects.Values.Any(p => p.Id != project.Id && p.Path == project.Path))
                throw new InvalidOperationException("This repository is already registered.");
            if (projects.TryGetValue(project.Id, out var previous) && project.Path != previous.Path &&
                items.Values.Any(t => t.ProjectId == project.Id))
                throw new InvalidOperationException("Create a new project for a different repository.");
            store.Save(project);
            projects[project.Id] = project;
            revision++;
        }
    }

    /// <inheritdoc/>
    public void Save(WorkItem draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        lock (gate)
        {
            if (!projects.ContainsKey(draft.ProjectId)) throw new ArgumentException("Select a project.");
            if (items.TryGetValue(draft.Id, out var current))
            {
                RequireIdle(current);
                if (current.ProjectId != draft.ProjectId)
                    throw new InvalidOperationException("A task cannot change its owner.");
                Commit(current.Edit(draft.Title, draft.Description, draft.Priority, draft.Model, draft.Effort,
                    draft.Instructions), "Task updated");
            }
            else
            {
                var last = items.Values.Select(t => t.Position).DefaultIfEmpty().Max();
                Commit(draft.Place(checked(last + 1)), "Queued");
            }
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public void Move(WorkItemId id, bool up)
    {
        lock (gate)
        {
            var item = items[id];
            if (item.Stage != Stage.Todo) throw new InvalidOperationException("Only TODO tasks can move.");
            var band = Tasks(item.ProjectId).Where(t => t.Stage == Stage.Todo && t.Priority == item.Priority).ToArray();
            var index = Array.IndexOf(band, item) + (up ? -1 : 1);
            if (index < 0 || index >= band.Length) return;
            var neighbor = band[index];
            var moved = item.Place(neighbor.Position);
            var swapped = neighbor.Place(item.Position);
            store.Save([moved, swapped]);
            items[id] = moved;
            items[neighbor.Id] = swapped;
            revision++;
        }
    }

    /// <inheritdoc/>
    public void Delete(WorkItemId id)
    {
        lock (gate)
        {
            RequireIdle(items[id]);
            store.Delete(items[id]);
            items.Remove(id);
            revision++;
        }
    }

    /// <inheritdoc/>
    public void Accept(WorkItemId id)
    {
        lock (gate)
        {
            var item = items[id];
            Commit(item.Accept(), "Accepted");
        }
    }

    /// <inheritdoc/>
    public void Schedule(bool enabled)
    {
        lock (gate)
        {
            running = enabled;
            Dispatch();
        }
    }

    /// <inheritdoc/>
    public void Start(WorkItemId id, bool fresh = false)
    {
        lock (gate)
        {
            var item = items[id];
            if (closing || Busy(item.ProjectId) || !item.CanRun)
                throw new InvalidOperationException("The project is busy or this task cannot be started.");
            Launch(item, fresh);
        }
    }

    /// <inheritdoc/>
    public void Stop(WorkItemId id)
    {
        lock (gate)
        {
            if (active.TryGetValue(id, out var session)) session.Cancel();
        }
    }

    /// <inheritdoc/>
    public void Respond(WorkItem prompt, HumanReply answer)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(answer);
        lock (gate)
        {
            if (!ReferenceEquals(items[prompt.Id], prompt) || !active.TryGetValue(prompt.Id, out var session)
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
        lock (gate)
        {
            closing = true;
            running = false;
            workers = active.Values.Select(s => s.Worker).ToArray();
            foreach (var session in active.Values.ToArray()) session.Cancel();
        }
        await Task.WhenAll(workers).ConfigureAwait(false);
    }

    private bool Busy(ProjectId project) => active.Keys.Any(id => items[id].ProjectId == project);

    private void Dispatch()
    {
        if (!running || closing) return;
        foreach (var id in projects.Keys)
            if (!Busy(id) && Tasks(id).FirstOrDefault(t => t.Stage == Stage.Todo) is { } next)
                Launch(next);
    }

    private void Launch(WorkItem item, bool fresh = false)
    {
        var project = projects[item.ProjectId];
        var started = item.Start(fresh);
        Commit(started, "Started");
        var session = new Session();
        active.Add(item.Id, session);
        session.Worker = Task.Run(() => ExecuteAsync(project, started, session));
    }

    private async Task ExecuteAsync(Project project, WorkItem item, Session session)
    {
        var id = item.Id;
        var token = session.Token;
        string? result = null;
        Exception? failure = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!repositories.Exists(project.Path)) throw new DirectoryNotFoundException(project.Path.Value);
            var attempt = new Attempt(project, item, thread =>
            {
                lock (gate)
                {
                    RequireCurrent(id, session);
                    Commit(items[id].Attach(thread), $"Thread {thread}");
                }
            }, (source, text) =>
            {
                lock (gate)
                {
                    RequireCurrent(id, session);
                    store.Save([], Event(items[id], source, text));
                    revision++;
                }
            }, (kind, message) =>
            {
                lock (gate)
                {
                    RequireCurrent(id, session);
                    var waiting = items[id].Wait(kind, message);
                    Commit(waiting, message, "Request");
                    return session.WaitAsync();
                }
            });
            result = await agent.ExecuteAsync(attempt, token);
        }
        catch (Exception error)
        {
            failure = error;
        }

        // Publish the terminal state and release the slot together, so an immediate retry is valid.
        lock (gate)
        {
            if (session.Waiting || result == null && failure == null)
                failure ??= new InvalidOperationException("The agent ended without resolving its request.");
            active.Remove(id);
            session.Dispose();
            if (token.IsCancellationRequested) Fail(items[id], Block.Interrupted, "Execution stopped.");
            else if (failure != null)
            {
                logger.LogWarning(failure, "Attempt failed for {TaskId}", id);
                var detail = string.IsNullOrWhiteSpace(failure.Message) ? failure.GetType().Name : failure.Message;
                Fail(items[id], failure is TurnFailedException ? Block.Failure : Block.Technical, detail);
            }
            else Commit(items[id].Complete(result!), "Ready for review");
            Dispatch();
        }
    }

    private void Fail(WorkItem item, Block kind, string reason) =>
        Commit(item.Fail(kind, reason), reason);

    private void RequireCurrent(WorkItemId id, Session session)
    {
        if (!active.TryGetValue(id, out var current) || current != session)
            throw new InvalidOperationException("This attempt has ended.");
        session.Token.ThrowIfCancellationRequested();
    }

    private void RequireIdle(WorkItem item)
    {
        if (active.ContainsKey(item.Id)) throw new InvalidOperationException("Stop this session first.");
    }

    private void Commit(WorkItem item, string message, string source = "Board")
    {
        store.Save([item], Event(item, source, message));
        items[item.Id] = item;
        revision++;
    }

    private static Entry Event(WorkItem item, string source, string text) =>
        new() { WorkItemId = item.Id, Attempt = item.Attempt, Source = source, Text = text };

    public long Revision { get { lock (gate) return revision; } }
    public bool Running { get { lock (gate) return running; } }

    private readonly IRepositoryProbe repositories;
    private readonly Lock gate = new();
    private readonly IBoardStore store;
    private readonly ICodingAgent agent;
    private readonly ILogger<Board> logger;
    private readonly Dictionary<ProjectId, Project> projects;
    private readonly Dictionary<WorkItemId, WorkItem> items;
    private readonly Dictionary<WorkItemId, Session> active = [];
    private long revision;
    private bool running;
    private bool closing;
}
