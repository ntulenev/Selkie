using Selkie.Models.Workflows;

namespace Selkie.Presentation;

/// <summary>
/// Built-in examples copied into the workspace independently of saved tasks.
/// </summary>
internal static class GraphTemplates
{
    internal static List<Workflow> Create()
    {
        var roles = AgentLibrary.Defaults().Workflows.First();
        var developer = roles.Developer;
        var architect = roles.Architect!;
        var reviewer = roles.Reviewer!;
        var qa = roles.Quality!;
        var release = roles.Release!;
        var graph = new WorkflowGraph
        {
            Nodes =
            [
                Node(START, NodeKind.Start, "Task input", LEFT, TOP),
                Node(DEV, NodeKind.Implement, "Implementation", MIDDLE, TOP, developer),
                Node(FORK, NodeKind.Parallel, "Parallel checks", RIGHT, TOP),
                Node(REVIEW, NodeKind.Check, "Code review", LEFT, BRANCH, reviewer),
                Node(QA, NodeKind.Check, "Regression check", MIDDLE, BRANCH, qa),
                Node(DESIGN, NodeKind.Check, "Architecture", RIGHT, BRANCH, architect),
                Node(JOIN, NodeKind.Join, "All checks pass", MIDDLE, RESULT),
                Node(GATE, NodeKind.Approval, "Approve release notes", LEFT, LAST),
                Node(NOTES, NodeKind.Release, "Release notes", MIDDLE, LAST, release),
                Node(FINISH, NodeKind.Finish, "Human review", RIGHT, LAST)
            ],
            Links =
            [
                new(START, DEV), new(DEV, FORK), new(FORK, REVIEW), new(FORK, QA), new(FORK, DESIGN),
                new(REVIEW, JOIN), new(QA, JOIN), new(DESIGN, JOIN), new(JOIN, DEV, true),
                new(JOIN, GATE), new(GATE, NOTES), new(NOTES, FINISH)
            ]
        };
        return
        [
            new Workflow { Name = "Parallel review", Developer = developer, Graph = graph },
            new Workflow
            {
                Name = "Simple implementation", Developer = developer,
                Graph = new WorkflowGraph
                {
                    Nodes = [graph.Nodes[0], graph.Nodes[1], graph.Nodes[^1] with { Y = TOP }],
                    Links = [new(START, DEV), new(DEV, FINISH)]
                }
            }
        ];
    }

    private static GraphNode Node(int id, NodeKind kind, string label, int x, int y, AgentProfile? profile = null) =>
        new() { Id = id, Kind = kind, Label = label, X = x, Y = y, Profile = profile };

    private const int LEFT = 30, MIDDLE = 306, RIGHT = 582;
    private const int TOP = 30, BRANCH = 188, RESULT = 344, LAST = 500;
    private const int START = 1;
    private const int DEV = 2;
    private const int FORK = 3;
    private const int REVIEW = 4;
    private const int QA = 5;
    private const int DESIGN = 6;
    private const int JOIN = 7;
    private const int GATE = 8;
    private const int NOTES = 9;
    private const int FINISH = 10;
}
