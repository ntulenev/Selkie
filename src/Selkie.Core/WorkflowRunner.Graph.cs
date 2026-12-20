using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Workflows;

namespace Selkie.Core;

/// <summary>
/// Interprets validated visual graphs in the current attempt, sharing its cancellation and turn budget.
/// </summary>
internal sealed partial class WorkflowRunner
{
    private async Task<string> RunGraphAsync(Workflow flow, WorkflowGraph graph, CancellationToken token)
    {
        var project = attempt.Project;
        if (graph.Nodes.Any(n => n.Kind == NodeKind.Build && !project.VerifyBuild ||
                                 n.Kind == NodeKind.Test && !project.VerifyTests))
            throw new TurnFailedException("Enable the required build or test in trusted project settings first.");

        if (project.Policy.CheckPreset == 0 && graph.Nodes.Any(n => n.Kind == NodeKind.Plugin))
            throw new TurnFailedException("Configure a trusted local verification plugin before using this graph.");

        var node = graph.Nodes.Single(n => n.Kind == NodeKind.Start);
        var visits = new Dictionary<int, int>();
        var report = "";
        var failures = 0;
        var passed = true;
        var implemented = false;
        var built = false;
        var checkedPlugin = false;
        var tested = false;
        var review = project.ReviewWithCodex;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            Mark(node, "Running");
            try
            {
                if (_turns + graph.TurnsFrom(node) + (review ? 1 : 0) > flow.Turns)
                    throw new TurnFailedException("Insufficient turns for the remaining workflow.");
                var context = $"{node.Prompt}\n{Tail(report)}";
                if (node.Kind != NodeKind.Join) passed = true;
                var output = "";
                switch (node.Kind)
                {
                    case NodeKind.Implement:
                    case NodeKind.Agent:
                    case NodeKind.Release:
                        output = await RoleAsync(node.Profile!, context, token, node.Kind == NodeKind.Implement);
                        if (node.Kind == NodeKind.Implement) implemented = true;
                        if (node.Profile!.Access != ProfileAccess.ReadOnly) built = tested = checkedPlugin = false;
                        break;
                    case NodeKind.Check:
                        (passed, output) = await VerdictAsync(node.Profile!, context, token);
                        break;
                    case NodeKind.Approval:
                        var reply = await attempt.Ask(Block.Approval,
                            $"{node.Label}\n{node.Prompt}\n\n{report}").WaitAsync(token);
                        passed = reply.Approved == true;
                        output = passed ? "Approved" : "Declined";
                        break;
                    case NodeKind.Build:
                    case NodeKind.Test:
                    case NodeKind.Plugin:
                        var build = node.Kind == NodeKind.Build;
                        var plugin = node.Kind == NodeKind.Plugin;
                        var checks = project with
                        {
                            VerifyBuild = build, VerifyTests = node.Kind == NodeKind.Test,
                            Policy = plugin ? project.Policy : project.Policy with { CheckPreset = 0 }
                        };
                        var log = "";
                        try
                        {
                            await verifier.VerifyAsync(checks, (source, text) =>
                            {
                                attempt.Log(source, text);
                                log += text + Environment.NewLine;
                            }, token);
                            if (plugin) checkedPlugin = true;
                            else if (build) built = true;
                            else tested = true;
                        }
                        catch (TurnFailedException failure)
                        {
                            passed = false;
                            if (plugin) checkedPlugin = false;
                            else if (build) built = false;
                            else tested = false;
                            log += failure.Message;
                        }
                        output = Tail(log);
                        break;
                    case NodeKind.Parallel:
                        var branches = graph.Targets(node.Id);
                        var results = await Task.WhenAll(branches.Select(n => BranchAsync(n, context, token)));
                        passed = results.All(r => r.Passed);
                        output = string.Join("\n\n", results.Select(r => r.Report));
                        break;
                    case NodeKind.Finish:
                        if (!implemented) throw new TurnFailedException("Workflow skipped implementation.");
                        if (project.VerifyBuild && !built || project.VerifyTests && !tested ||
                            project.Policy.CheckPreset > 0 && !checkedPlugin)
                            await verifier.VerifyAsync(project with
                            {
                                Policy = checkedPlugin ? project.Policy with { CheckPreset = 0 } : project.Policy,
                                VerifyBuild = project.VerifyBuild && !built,
                                VerifyTests = project.VerifyTests && !tested
                            }, attempt.Log, token);
                        if (review)
                        {
                            BeginTurn("Independent project review", token);
                            report += "\n\nProject review\n" + await ReviewAsync(Tail(report), token);
                        }
                        Mark(node, "Passed");
                        return report.Trim();
                }

                if (output.Length > 0) report += $"\n\n{node.Label}\n{output}";
                if (node.Kind == NodeKind.Parallel)
                {
                    Mark(node, "Passed");
                    node = graph.Targets(graph.Targets(node.Id)[0].Id).Single();
                    continue;
                }
                if (!passed)
                {
                    var route = graph.Targets(node.Id, true).SingleOrDefault();
                    if (route == null || failures >= flow.Retries || visits.GetValueOrDefault(node.Id) >= node.Retries)
                        throw new TurnFailedException($"{node.Label} failed. No remaining route. {Tail(report)}");
                    failures++;
                    visits[node.Id] = visits.GetValueOrDefault(node.Id) + 1;
                    Mark(node, "Retry");
                    report += $"\nCorrection {failures}/{flow.Retries}. Address the failed step above.";
                    node = route;
                    continue;
                }
                Mark(node, "Passed");
                node = graph.Targets(node.Id).Single();
            }
            catch
            {
                if (!token.IsCancellationRequested) Mark(node, "Failed");
                throw;
            }
        }
    }

    private async Task<(bool Passed, string Report)> BranchAsync(GraphNode node, string context,
        CancellationToken token)
    {
        Mark(node, "Running");
        try
        {
            var prompt = $"{node.Prompt}\n{context}";
            var (ok, text) = node.Kind == NodeKind.Check
                ? await VerdictAsync(node.Profile!, prompt, token, parallel: true)
                : (true, await RoleAsync(node.Profile!, prompt, token, parallel: true));
            Mark(node, ok ? "Passed" : "Failed");
            return (ok, $"{node.Label}\n{text}");
        }
        catch
        {
            if (!token.IsCancellationRequested) Mark(node, "Failed");
            throw;
        }
    }

    private void Mark(GraphNode node, string status) =>
        attempt.Progress?.Invoke("Workflow", $"{node.Label} · {status}", new EventContext
        {
            Kind = EventKind.Workflow, ThreadId = "", TurnId = "", NodeId = node.Id, NodeStatus = status
        });

    private static string Tail(string value) =>
        value.Length <= MAX_CONTEXT ? value : value[^MAX_CONTEXT..];

    private const int MAX_CONTEXT = 16000;
}
