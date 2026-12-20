using Microsoft.Extensions.Logging;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Dispatch, prompt handling and shutdown for the local board.
/// </summary>
public sealed partial class Board : IAsyncDisposable
{
    /// <summary>
    /// Controls automatic dispatch without interrupting existing work.
    /// </summary>
    /// <param name="enabled">
    /// Whether queued tasks may start automatically.
    /// </param>
    public void Schedule(bool enabled)
    {
        lock (gate)
        {
            running = enabled;
            Dispatch();
        }
    }

    /// <summary>
    /// Starts a specific queued task or retries a stopped attempt.
    /// </summary>
    /// <param name="id">
    /// Task to run immediately.
    /// </param>
    /// <param name="fresh">
    /// Discard a broken thread reference and start a new session.
    /// </param>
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

    /// <summary>
    /// Cancels a running or waiting attempt.
    /// </summary>
    /// <param name="id">
    /// Active task.
    /// </param>
    public void Stop(WorkItemId id)
    {
        lock (gate)
        {
            if (active.TryGetValue(id, out var session)) session.Stop.Cancel();
        }
    }

    /// <summary>
    /// Responds to the displayed prompt only, including explicit one-time approval decisions.
    /// </summary>
    /// <param name="prompt">
    /// Snapshot that the user reviewed.
    /// </param>
    /// <param name="answer">
    /// Question answer or approval decision.
    /// </param>
    public void Respond(WorkItem prompt, string answer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(answer);
        lock (gate)
        {
            if (!ReferenceEquals(items[prompt.Id], prompt) || !active.TryGetValue(prompt.Id, out var session)
                || session.Pending == null || session.Stop.IsCancellationRequested)
                throw new InvalidOperationException("This request is no longer active.");
            if (prompt.Block == Block.Approval && answer is not (Approve or Decline))
                throw new ArgumentException("Choose Approve or Decline.");
            Commit(prompt.Resume(), answer, "You");
            session.Pending.SetResult(answer);
            session.Pending = null;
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
            foreach (var session in active.Values.ToArray()) session.Stop.Cancel();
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
        var token = session.Stop.Token;
        string? result = null;
        Exception? failure = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!IsRepository(project.Path.Value)) throw new DirectoryNotFoundException(project.Path.Value);
            var attempt = new Attempt(project, item, thread =>
            {
                lock (gate) Commit(items[id].Attach(thread), $"Thread {thread}");
            }, (source, text) =>
            {
                lock (gate)
                {
                    store.Save([], Event(items[id], source, text));
                    revision++;
                }
            }, (kind, message) =>
            {
                lock (gate)
                {
                    token.ThrowIfCancellationRequested();
                    session.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    var waiting = items[id].Wait(kind, message);
                    Commit(waiting, message, "Request");
                    return session.Pending.Task.WaitAsync(token);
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
            active.Remove(id);
            session.Stop.Dispose();
            if (token.IsCancellationRequested) Fail(items[id], Block.Interrupted, "Execution stopped.");
            else if (failure != null)
            {
                logger.LogWarning(failure, "Attempt failed for {TaskId}", id);
                Fail(items[id], failure is TurnFailedException ? Block.Failure : Block.Technical, failure.Message);
            }
            else Commit(items[id].Complete(result!), "Ready for review");
            Dispatch();
        }
    }

    private void Fail(WorkItem item, Block kind, string reason) =>
        Commit(item.Fail(kind, reason), reason);

    public const string Approve = "Approve";
    public const string Decline = "Decline";
}
