using System.Text.Json;
using Selkie.Models.Workflows;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Tests;

public sealed class GraphTests
{
    [Fact]
    public void ValidatesBoundedLoopsAndPreservesProfileEqualityOnRoundTrip()
    {
        var plan = Example();
        plan.Validate();
        Assert.Equal(plan, JsonSerializer.Deserialize<Workflow>(JsonSerializer.Serialize(plan)));
        var graph = plan.Graph!;
        Assert.Equal(3, graph.TurnsFrom(graph.Nodes[0]));
        Assert.Throws<ArgumentException>(() => (plan with { Turns = 2 }).Validate());
        Assert.Throws<ArgumentException>(() => new WorkflowGraph
        {
            Nodes = graph.Nodes, Links = [.. graph.Links, new GraphLink(2, 1)]
        }.Validate());
        Assert.Throws<ArgumentException>(() => new WorkflowGraph
        {
            Nodes = graph.Nodes.SetItem(3, graph.Nodes[3] with { Kind = NodeKind.Agent, Profile = plan.Developer }),
            Links = graph.Links
        }.Validate());
        Assert.Throws<ArgumentException>(() => new WorkflowGraph
        {
            Nodes = graph.Nodes, Links = [.. graph.Links, new GraphLink(4, 2, true)]
        }.Validate());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExchangesTemplatesWithoutTaskState(bool yaml)
    {
        var flow = Example();
        var text = GraphDocument.Write(flow, yaml);
        Assert.Equal(flow, GraphDocument.Read(text, yaml));
        Assert.DoesNotContain("FullAccess", text);
        Assert.Throws<InvalidDataException>(() => GraphDocument.Read("Nodes: &a [*a]", true));
    }

    internal static Workflow Example()
    {
        var dev = new AgentProfile { Name = "Dev", Instructions = "Implement", Access = ProfileAccess.Task };
        var check = new AgentProfile { Name = "QA", Instructions = "Review" };
        return new Workflow
        {
            Name = "Parallel", Developer = dev,
            Graph = new WorkflowGraph
            {
                Nodes =
                [
                    new() { Id = 1, Kind = NodeKind.Start, Label = "Start" },
                    new() { Id = 2, Kind = NodeKind.Implement, Label = "Develop", Profile = dev },
                    new() { Id = 3, Kind = NodeKind.Parallel, Label = "Fork" },
                    new() { Id = 4, Kind = NodeKind.Check, Label = "Review", Profile = check },
                    new() { Id = 5, Kind = NodeKind.Check, Label = "QA", Profile = check },
                    new() { Id = 6, Kind = NodeKind.Join, Label = "Join" },
                    new() { Id = 7, Kind = NodeKind.Finish, Label = "Review result" }
                ],
                Links = [new(1, 2), new(2, 3), new(3, 4), new(3, 5), new(4, 6), new(5, 6),
                    new(6, 2, true), new(6, 7)]
            }
        };
    }
}
