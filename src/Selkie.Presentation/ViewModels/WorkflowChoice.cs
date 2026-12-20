using Selkie.Models.Workflows;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// A reusable workflow, a single role, or the default task execution path.
/// </summary>
/// <param name="Label">
/// Display name including the origin of the selection.
/// </param>
/// <param name="Plan">
/// Pinned settings or null for standard tasks.
/// </param>
public sealed record WorkflowChoice(string Label, Workflow? Plan)
{
    internal static IEnumerable<WorkflowChoice> From(WorkspaceData workspace)
    {
        yield return new WorkflowChoice("Standard task", null);
        var library = workspace.Agents;
        foreach (var flow in library.Workflows) yield return new WorkflowChoice(flow.Name, flow);
        foreach (var graph in workspace.VisualWorkflows) yield return new WorkflowChoice($"Graph · {graph.Name}", graph);
        foreach (var profile in library.Profiles)
            yield return new WorkflowChoice($"Agent · {profile.Name}", new Workflow
            {
                Name = profile.Name, Developer = profile, Turns = SINGLE_ROLE_BUDGET, Retries = 0
            });
    }

    public string Summary
    {
        get
        {
            if (Plan == null) return "";
            var steps = new[]
            {
                Plan.Architect?.Name, Plan.ApprovePlan ? "Approval" : null, Plan.Developer.Name,
                Plan.Documentation?.Name, Plan.Reviewer?.Name, Plan.Quality?.Name,
                Plan.Release != null ? "Approval" : null, Plan.Release?.Name
            };
            var turns = Plan.Turns == 1 ? "1 turn" : $"{Plan.Turns} turns";
            var fixes = Plan.Retries == 1 ? "1 correction" : $"{Plan.Retries} corrections";
            var route = Plan.Graph is { } graph ? $"Visual workflow · {graph.Nodes.Length} nodes"
                : string.Join(" → ", steps.Where(s => s != null));
            return route + $"\n{turns} · {fixes} · {Plan.Minutes} min";
        }
    }

    public bool CanGrant => Plan == null || Plan.Developer.Access == ProfileAccess.Task ||
        Plan.Documentation?.Access == ProfileAccess.Task || Plan.Graph?.Nodes.Any(
            n => n.Profile?.Access == ProfileAccess.Task) == true;

    // Reserve room for the optional independent project review.
    private const int SINGLE_ROLE_BUDGET = 2;
}
