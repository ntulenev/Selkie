using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class SchedulerTests : IAsyncLifetime
{
    public Task InitializeAsync()
    {
        folder.CreateSubdirectory(".git");
        project = new Project { Name = "Local", Path = folder.FullName };
        store = new SqliteStore(Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "db") }));
        board = new Board(store, agent, logs.CreateLogger<Board>());
        board.Save(project);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await board.DisposeAsync();
        logs.Dispose();
        folder.Delete(true);
    }

    [Fact]
    public async Task OrdersFiveTasksAndWaitsForHumanWithoutStartingAnother()
    {
        var order = new List<string>();
        agent.Run = async (attempt, _) =>
        {
            order.Add(attempt.Item.Title);
            if (attempt.Item.Title == "4")
            {
                attempt.Thread("saved");
                Assert.Equal("Yes", await attempt.Ask(Block.Question, "Proceed?"));
                Assert.Equal(Board.Decline, await attempt.Ask(Block.Approval, "Write?"));
            }
            attempt.Log("Agent", "Working");
            return "Ready";
        };
        for (var i = 0; i < 5; i++)
            board.Save(NewTask(i.ToString()) with { Priority = i == 4 ? Priority.High : Priority.Normal });
        board.Move(Items()[2].Id, true);
        board.Schedule(true);
        var prompt = await WaitFor(t => t.Block == Block.Question);
        Assert.Throws<InvalidOperationException>(() => board.Start(Items()[0].Id));
        Assert.Throws<InvalidOperationException>(() => board.Delete(prompt.Id));
        board.Schedule(false);
        board.Respond(prompt, "Yes");
        var approval = await WaitFor(t => t.Block == Block.Approval);
        Assert.Throws<InvalidOperationException>(() => board.Respond(prompt, "Yes"));
        board.Respond(approval, Board.Decline);
        var first = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Single(order);
        Assert.Equal("saved", first.ThreadId);
        board.Accept(first.Id);
        board.Schedule(true);
        await WaitFor(t => t.Title == "3" && t.Stage == Stage.Review);
        Assert.Equal(["4", "1", "0", "2", "3"], order);
        Assert.Equal(4, Items().Count(t => t.Stage == Stage.Review));
        Assert.Contains(board.History(first.Id), e => e.Text == "Working");
        Assert.Equal(Stage.Done, store.Tasks().Single(t => t.Id == first.Id).Stage);
    }

    [Fact]
    public async Task CancelsWaitingSessionAndRetriesSameThread()
    {
        agent.Run = async (a, _) =>
        {
            a.Thread("old");
            return await a.Ask(Block.Question, "Continue?");
        };
        var task = NewTask("Resume");
        board.Save(task);
        board.Start(task.Id);
        await WaitFor(t => t.Block == Block.Question);
        board.Stop(task.Id);
        await WaitFor(t => t.Block == Block.Interrupted);
        agent.Run = (a, _) => Task.FromResult(a.Item.ThreadId!);
        board.Start(task.Id);
        var retried = await WaitFor(t => t.Stage == Stage.Review);
        Assert.Equal("old", retried.Result);
        Assert.Equal(2, retried.Attempt);
    }

    [Fact]
    public async Task RestoresInterruptedTasksAndDistinguishesFailures()
    {
        store.Save([NewTask("crash") with { Stage = Stage.InProgress, ThreadId = "persisted" }]);
        await board.DisposeAsync();
        board = new Board(store, agent, logs.CreateLogger<Board>());
        var recovered = Assert.Single(Items());
        Assert.Equal(Block.Interrupted, recovered.Block);
        agent.Run = (_, _) => throw new TurnFailedException("failed");
        board.Start(recovered.Id);
        await WaitFor(t => t.Block == Block.Failure);
        agent.Run = (_, _) => throw new IOException("offline");
        board.Start(recovered.Id, fresh: true);
        Assert.Null((await WaitFor(t => t.Block == Block.Technical)).ThreadId);
    }

    [Fact]
    public async Task IsolatesRepositoriesAndRecoversAbandonedApprovals()
    {
        var other = folder.CreateSubdirectory("other");
        other.CreateSubdirectory(".git");
        var second = new Project { Name = "Other", Path = other.FullName };
        board.Save(second);
        agent.Run = (a, _) => a.Ask(Block.Approval, "Allow command?");
        board.Save(NewTask("Waiting"));
        board.Save(NewTask("Other repo") with { ProjectId = second.Id });
        board.Schedule(true);
        var prompt = await WaitFor(t => t.Block == Block.Approval);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (board.Tasks(second.Id).Single().Block != Block.Approval)
            await Task.Delay(10, timeout.Token);
        await board.DisposeAsync();
        Assert.All(store.Tasks(), item => Assert.Equal(Block.Interrupted, item.Block));

        // Simulate a process crash after a request was persisted but before a response.
        store.Save([prompt]);
        board = new Board(store, agent, logs.CreateLogger<Board>());
        Assert.Equal(Block.Interrupted, Assert.Single(Items()).Block);
        Assert.Throws<InvalidOperationException>(() => board.Respond(prompt, Board.Approve));
    }

    [Fact]
    public void ValidatesProjectsAndEditsTasks()
    {
        Assert.Throws<ArgumentException>(() => board.Save(project with { MaxConcurrency = 2 }));
        Assert.Throws<ArgumentException>(() => board.Save(project with { Path = "missing" }));
        Assert.Throws<InvalidOperationException>(() => board.Save(project with { Id = Guid.NewGuid() }));
        var task = NewTask("Draft");
        board.Save(task);
        board.Save(task with { Title = "Edited", Priority = Priority.High });
        Assert.Equal("Edited", Assert.Single(Items()).Title);
        board.Delete(task.Id);
        Assert.Empty(Items());
    }

    private WorkItem NewTask(string title) => new() { Title = title, ProjectId = project.Id };
    private WorkItem[] Items() => board.Tasks(project.Id);

    private async Task<WorkItem> WaitFor(Func<WorkItem, bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            if (Items().FirstOrDefault(condition) is { } task) return task;
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class FakeAgent : ICodingAgent
    {
        public Task<string> ExecuteAsync(Attempt attempt, CancellationToken token) => Run(attempt, token);
        public Func<Attempt, CancellationToken, Task<string>> Run { get; set; } = null!;
    }

    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory();
    private readonly FakeAgent agent = new();
    private readonly LoggerFactory logs = new();
    private Project project = null!;
    private Board board = null!;
    private SqliteStore store = null!;
}
