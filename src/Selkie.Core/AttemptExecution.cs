using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Runs preflight, worktree preparation, model selection and checkpoint-aware workflow execution.
/// </summary>
/// <param name="store">
/// Previous checkpoint records.
/// </param>
/// <param name="agent">
/// Coding provider.
/// </param>
/// <param name="verifier">
/// Host verification commands.
/// </param>
/// <param name="git">
/// Checkout operations.
/// </param>
/// <param name="repositories">
/// Repository availability checks.
/// </param>
/// <param name="responses">
/// Review response decoder.
/// </param>
/// <param name="probe">
/// Optional environment preflight.
/// </param>
/// <param name="catalog">
/// Optional model selection.
/// </param>
public sealed class AttemptExecution(IBoardStore store, ICodingAgent agent, IVerifier verifier,
    IGitWorkspace git, IRepositoryProbe repositories, IAgentResponses responses,
    IEnvironmentProbe? probe = null,
    IModelCatalog? catalog = null) : IAttemptExecution
{
    /// <inheritdoc/>
    public async Task<string> VerifyReleaseAsync(Project project, CancellationToken token)
    {
        var report = new System.Text.StringBuilder();
        var checks = project with
        {
            VerifyBuild = true, VerifyTests = true,
            Policy = project.Policy with { Languages = project.Policy.Languages.Full() }
        };
        await verifier.VerifyAsync(checks, (source, text) =>
        {
            if (source == "Tests") report.AppendLine(text);
        }, token);
        return $"Build and test commands passed. {report}";
    }

    /// <inheritdoc/>
    public async Task<(Project Project, string? Revision)> PrepareAsync(Project project, WorkItem item,
        IReadOnlyList<WorkItem> dependencies, Action<string, string> log, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (probe != null)
        {
            var findings = await probe.InspectAsync(project with { UseWorktrees = item.Isolated }, token);
            foreach (var issue in findings.Where(f => f.Warning || f.Blocks))
                log("Preflight", $"{issue.Name} · {issue.Detail}");
            if (findings.FirstOrDefault(f => f.Blocks) is { } stop)
                throw new InvalidOperationException($"{stop.Name} · {stop.Detail}");
            log("Preflight", "Required environment checks passed.");
        }
        if (!repositories.Exists(project.Path)) throw new DirectoryNotFoundException(project.Path.Value);
        if (dependencies.Count > 0)
            await git.CheckDependenciesAsync(project, item, dependencies, token);
        if (item.Isolated)
        {
            var workspace = await git.PrepareAsync(project, item, token);
            if (dependencies.Count > 0 && item.BaseRevision != null)
                await git.CheckDependenciesAsync(project, item, dependencies, token);
            project = project with { Path = workspace.Path };
            if (project.Policy.SaveCheckpoints)
                log("Checkpoint", await git.CheckpointAsync(project, item, token));
            return (project, workspace.Revision);
        }
        if (project.Policy.SaveCheckpoints)
            log("Checkpoint", await git.CheckpointAsync(project, item, token));
        return (project, null);
    }

    /// <inheritdoc/>
    public async Task<string> ExecuteAsync(Attempt attempt, IExecutionSession session, CancellationToken token)
    {
        var item = attempt.Item;
        var project = attempt.Project;
        if (project.Policy.RouteModels && catalog != null && item.Model == "" && item.Effort == "" &&
            project.Model == "" && project.Effort == "")
        {
            var choices = await catalog.ListAsync(token);
            var complex = item.Dependencies.Length > 0 || item.Workflow != null ||
                item.Description.Length >= DETAILED_TASK;
            var model = complex ? choices.FirstOrDefault(m => m.IsDefault) :
                choices.FirstOrDefault(m => m.Id.Contains("mini", StringComparison.OrdinalIgnoreCase));
            model ??= choices.FirstOrDefault(m => m.IsDefault);
            if (model != null)
            {
                var effort = complex ? "high" : "low";
                project = project with { Model = model.Id, Effort = model.Efforts.Contains(effort)
                    ? effort : model.DefaultEffort };
                attempt.Log("Routing", $"{project.Model} · {project.Effort}");
            }
        }
        var workflow = new WorkflowRunner(agent, verifier, attempt with { Project = project }, session, responses);
        if (item.Workflow != null && item.Isolated && !item.FullAccess &&
            item.Attachments.IsEmpty && item.FollowUpFiles.IsEmpty)
        {
            var previous = session.Resume ? store.Checkpoints(item.Id, item.Attempt - 1) : [];
            await workflow.EnableCheckpointsAsync(() => git.FingerprintAsync(project.Path, token), previous);
        }
        session.Watch(project.Policy.IdleLimit);
        try { return await workflow.ExecuteAsync(token); }
        finally { session.Watch(0); }
    }

    private const int DETAILED_TASK = 800;
}
