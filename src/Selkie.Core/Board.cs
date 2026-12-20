using Microsoft.Extensions.Logging;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Serializes board transitions and dispatches at most one live session per repository.
/// </summary>
public sealed partial class Board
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
    public Board(IBoardStore store, ICodingAgent agent, ILogger<Board> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        this.store = store;
        this.agent = agent;
        this.logger = logger;
        projects = store.Projects().ToDictionary(p => p.Id);
        items = store.Tasks().ToDictionary(t => t.Id);
        foreach (var task in items.Values.ToArray())
            if (task.Stage == Stage.InProgress || task.Block is Block.Question or Block.Approval)
                Fail(task, Block.Interrupted, "Session interrupted. Retry to resume the saved thread.");
    }

    /// <summary>
    /// Returns a stable snapshot ordered for the sidebar.
    /// </summary>
    public Project[] Projects()
    {
        lock (gate) return projects.Values.OrderBy(p => p.Name).ToArray();
    }

    /// <summary>
    /// Returns the current queue followed by other board columns.
    /// </summary>
    /// <param name="project">
    /// Selected project.
    /// </param>
    public WorkItem[] Tasks(ProjectId project)
    {
        lock (gate) return items.Values.Where(t => t.ProjectId == project).OrderBy(t => t.Stage)
            .ThenByDescending(t => t.Priority).ThenBy(t => t.Position).ToArray();
    }

    /// <summary>
    /// Loads the selected transcript on demand.
    /// </summary>
    /// <param name="id">
    /// Task identifier.
    /// </param>
    public Entry[] History(WorkItemId id) => store.History(id);

    /// <summary>
    /// Validates the worktree and saves its execution defaults.
    /// </summary>
    /// <param name="project">
    /// Proposed settings.
    /// </param>
    public void Save(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (!IsRepository(project.Path.Value))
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

    /// <summary>
    /// Adds a queued task or edits only the user-owned fields of an inactive task.
    /// </summary>
    /// <param name="draft">
    /// Task identity and editable values.
    /// </param>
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

    /// <summary>
    /// Swaps adjacent tasks of equal priority.
    /// </summary>
    /// <param name="id">
    /// Queued task.
    /// </param>
    /// <param name="up">
    /// Move toward the front of the queue.
    /// </param>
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

    /// <summary>
    /// Deletes an inactive task and its transcript.
    /// </summary>
    /// <param name="id">
    /// Task to remove.
    /// </param>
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

    /// <summary>
    /// Records the user's acceptance of successful work.
    /// </summary>
    /// <param name="id">
    /// Task awaiting review.
    /// </param>
    public void Accept(WorkItemId id)
    {
        lock (gate)
        {
            var item = items[id];
            Commit(item.Accept(), "Accepted");
        }
    }

    private static bool IsRepository(string path)
    {
        var git = Path.Combine(path, ".git");
        return Directory.Exists(git) || File.Exists(git);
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
