using Selkie.Models.Board;
using Selkie.Models.Projects;
using Xunit;

namespace Selkie.Tests;

public sealed class TaskInvariantTests
{
    [Fact]
    public void BranchNamesAreSafeAndPinnedAcrossRetries()
    {
        var task = new WorkItem(ProjectId.New(), "Fix café / Тест !").Start(false, true, "feature/{task-id}-{title}");
        Assert.Equal($"feature/{task.Id.Value:N}-fix-café-тест", task.Branch);
        Assert.Equal(task.Branch, task.Fail(Block.Failure, "stop").Edit("changed", "", Priority.Low).Start().Branch);
        foreach (var invalid in new[] { "main", "-{task-id}", "../{task-id}", "ok/{task-id}.lock", "{task-id}/{bad}" })
            Assert.Throws<ArgumentException>(() => BranchTemplate.Expand(invalid, Guid.NewGuid(), "A"));
    }

    [Fact]
    public void IdentityAndQueueRulesRejectInvalidInput()
    {
        Assert.Throws<ArgumentException>(() => new ProjectId(Guid.Empty));
        Assert.Throws<ArgumentException>(() => new WorkItemId(Guid.Empty));
        Assert.Throws<ArgumentException>(() => new RepositoryPath("relative"));
        var root = new RepositoryPath(Path.GetTempPath());
        Assert.Equal(root, new RepositoryPath(Path.Combine(root.Value.ToUpperInvariant(), ".")));
        Assert.Throws<ArgumentException>(() => new Project(" ", root));
        Assert.Throws<ArgumentException>(() => new WorkItem(ProjectId.New(), " "));
        var task = new WorkItem(ProjectId.New(), " first ");
        Assert.Equal("first", task.Title);
        Assert.Throws<ArgumentOutOfRangeException>(() => task.Place(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => task.Edit("Title", "", (Priority)44));
        Assert.Throws<InvalidOperationException>(() => task.Complete("early"));
        Assert.Throws<InvalidOperationException>(() => task.Accept());
    }

    [Fact]
    public void OnlyAnsweredRequestsMayContinueAnAttempt()
    {
        var running = new WorkItem(ProjectId.New(), "Build").Start().Attach("thread");
        Assert.Throws<InvalidOperationException>(() => running.Attach("other"));
        Assert.Throws<ArgumentOutOfRangeException>(() => running.Wait(Block.Failure, "Invalid"));
        var waiting = running.Wait(Block.Question, "Proceed?");
        Assert.Throws<InvalidOperationException>(() => waiting.Edit("Changed", "", Priority.Low));
        Assert.Throws<InvalidOperationException>(() => waiting.Start());
        Assert.Throws<InvalidOperationException>(() => waiting.Complete("unanswered"));
        var reviewed = waiting.Resume().Complete("Ready").Accept();
        Assert.Equal(1, reviewed.Attempt);
        Assert.Equal("thread", reviewed.ThreadId);
        Assert.Equal("Proceed?", waiting.Reason);
        Assert.Equal(Stage.Done, reviewed.Stage);
        Assert.Throws<InvalidOperationException>(() => reviewed.Start());
        Assert.Throws<InvalidOperationException>(() => reviewed.Accept());
        Assert.Throws<InvalidOperationException>(() => reviewed.Fail(Block.Failure, "late failure"));
    }
}
