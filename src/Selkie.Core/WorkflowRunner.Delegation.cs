using Selkie.Abstractions;
using Selkie.Models.Workflows;

namespace Selkie.Core;

/// <summary>
/// Schedules only allowlisted read-only advisory work inside the existing turn budget.
/// </summary>
internal sealed partial class WorkflowRunner
{
    private async Task<string> DelegateAsync(Workflow flow, string plan, CancellationToken token)
    {
        var spare = flow.Turns - _turns - flow.MinimumTurns(false, attempt.Project.ReviewWithCodex);
        if (spare < MIN_DELEGATION)
            throw new TurnFailedException("Reserve at least three extra turns for specialist delegation.");
        var limit = Math.Min(MAX_SPECIALISTS, spare - COORDINATOR_TURNS);
        var lead = new AgentProfile
        {
            Name = "Coordinator", Access = ProfileAccess.ReadOnly,
            Instructions = "Plan a focused review without changing the repository."
        };
        var answer = await RoleAsync(lead, $"""
            Delegate one to {limit} independent questions to specialists. Use each role once at most.
            Allowed roles are Architecture, Testing, Security and Documentation.
            Return only a JSON object mapping role names to short questions.
            {Tail(plan)}
            """, token, validCheckpoint: text => Assignments(text, limit) != null);
        var tasks = Assignments(answer, limit) ??
            throw new TurnFailedException("Coordinator returned an invalid assignment list.");
        var results = await Task.WhenAll(tasks.Select(async pair =>
        {
            var profile = lead with { Name = pair.Key, Instructions = $"Assess the task as a {pair.Key} specialist." };
            attempt.Log("Delegation", $"{pair.Key} · {pair.Value}");
            var result = await RoleAsync(profile, $"{pair.Value}\n{Tail(plan)}", token, parallel: true);
            return $"{pair.Key}\n{Tail(result)}";
        }));
        var shared = string.Join("\n\n", results);
        var synthesis = await RoleAsync(lead, "Identify disagreements, reconcile recommendations and list " +
            "unresolved risks. Do not grant permissions.\n" + Tail(shared), token);
        return "\nSpecialist recommendations\n" + Tail(synthesis);
    }

    private IReadOnlyDictionary<string, string>? Assignments(string answer, int limit)
    {
        var tasks = responses.ReadAssignments(answer);
        if (tasks == null || tasks.Count < 1 || tasks.Count > limit ||
            tasks.Any(t => !_roles.Contains(t.Key) || string.IsNullOrWhiteSpace(t.Value) ||
                t.Value.Length > MAX_QUESTION)) return null;
        return tasks;
    }

    private static readonly string[] _roles = ["Architecture", "Testing", "Security", "Documentation"];
    private const int COORDINATOR_TURNS = 2;
    private const int MIN_DELEGATION = COORDINATOR_TURNS + 1;
    private const int MAX_SPECIALISTS = 4;
    private const int MAX_QUESTION = 1000;
}
