using Selkie.Models.Board;
using Selkie.Models.Workflows;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class RecoveryBoundaryTests
{
    [Fact]
    public void RejectsUnusableHistoryBeforeReplacingCurrentWorkspace()
    {
        var atLimit = new WorkspaceData
        {
            RecentTasks = Enumerable.Repeat(Guid.NewGuid(), WorkspaceData.HistoryCapacity).ToList(),
            RecentCommands = Enumerable.Repeat("Open", WorkspaceData.HistoryCapacity).ToList()
        };
        atLimit.Validate();
        atLimit.RecentTasks.Add(Guid.NewGuid());
        Assert.Throws<ArgumentException>(atLimit.Validate);
        atLimit.RecentTasks.Clear();
        atLimit.RecentCommands.Add("Close");
        Assert.Throws<ArgumentException>(atLimit.Validate);
        atLimit.RecentCommands = [" "];
        Assert.Throws<ArgumentException>(atLimit.Validate);
        Assert.Throws<ArgumentException>(new WorkspaceData { RecentTasks = null! }.Validate);
        Assert.Throws<ArgumentException>(new WorkspaceData { RecentCommands = null! }.Validate);
    }

    [Fact]
    public void RejectsBrokenFeedbackSnapshotsBeforeOpeningTheEditor()
    {
        var data = new WorkspaceData();
        var key = Guid.NewGuid();
        var valid = new ReviewDraft(1, "", []);
        data.ReviewDrafts[key] = valid;
        data.Validate();
        foreach (var invalid in new ReviewDraft[]
        {
            null!, valid with { Text = null! }, valid with { Attempt = 0 }, valid with { Files = default }
        })
        {
            data.ReviewDrafts[key] = invalid;
            Assert.Throws<ArgumentException>(data.Validate);
        }
        data.ReviewDrafts.Clear();
        data.ReviewDrafts[Guid.Empty] = valid;
        Assert.Throws<ArgumentException>(data.Validate);
    }

    [Fact]
    public void RejectsInvalidSavedWorkflowNodes()
    {
        var data = new WorkspaceData();
        var workflow = data.VisualWorkflows.First(row => row.Graph != null);
        var graph = workflow.Graph!;
        var node = graph.Nodes.First();
        foreach (var invalid in new[]
        {
            node with { Id = 0 }, node with { Kind = (NodeKind)(-1) },
            node with { X = -1 }, node with { Y = -1 },
            node with { X = GraphNode.MAX_POSITION + 1 }, node with { Y = GraphNode.MAX_POSITION + 1 }
        })
        {
            var changed = new WorkflowGraph { Nodes = graph.Nodes.SetItem(0, invalid), Links = graph.Links };
            Assert.Throws<ArgumentException>(changed.Validate);
        }
    }
}
