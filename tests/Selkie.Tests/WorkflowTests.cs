using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;
using Xunit;

namespace Selkie.Tests;

public sealed class WorkflowTests
{
    [Fact]
    public void ValidatesRolePermissionsAndLimitsAndReplacesThreadsOnlyForChangedPlans()
    {
        var developer = new AgentProfile { Name = "Dev", Instructions = "Code", Access = ProfileAccess.Task };
        var plan = new Workflow { Name = "Build", Developer = developer };
        var task = new WorkItem(new ProjectId(Guid.NewGuid()), "Build");
        Assert.Throws<ArgumentException>(() => task.WithWorkflow(plan with { Reviewer = developer }));
        Assert.Throws<ArgumentException>(() => task.WithWorkflow(plan with { ApprovePlan = true }));
        Assert.Throws<ArgumentException>(() => task.WithWorkflow(plan with { Retries = 6 }));
        Assert.Throws<ArgumentException>(() => task.WithWorkflow(plan with { Turns = 1, Documentation = developer }));
        Assert.Throws<ArgumentException>(() => task.WithWorkflow(plan with { Minutes = 0 }));
        var active = task.WithWorkflow(plan).Start().Attach("first");
        Assert.Throws<InvalidOperationException>(() => active.WithWorkflow(null));
        var stopped = active.Fail(Block.Interrupted, "Stopped");
        Assert.Equal("first", stopped.WithWorkflow(plan with { }).ThreadId);
        Assert.Null(stopped.WithWorkflow(plan with { Minutes = 20 }).ThreadId);
        Assert.Null(stopped.WithWorkflow(null).ThreadId);
    }
}
