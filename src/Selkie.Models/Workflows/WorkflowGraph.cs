using System.Collections.Immutable;

namespace Selkie.Models.Workflows;

/// <summary>
/// Directed workflow with bounded feedback edges and isolated parallel review groups.
/// </summary>
public sealed class WorkflowGraph : IEquatable<WorkflowGraph>
{
    /// <summary>
    /// Rejects disconnected operations, implicit cycles, unsafe concurrency and invalid terminal paths.
    /// </summary>
    public void Validate()
    {
        if (Nodes.IsDefaultOrEmpty || Links.IsDefaultOrEmpty || Nodes.Length > MAX_NODES ||
            Nodes.Any(n => n == null) || Links.Any(l => l == null) ||
            Nodes.DistinctBy(n => n.Id).Count() != Nodes.Length || Links.Distinct().Count() != Links.Length)
            throw new ArgumentException($"Use unique nodes and connections with up to {MAX_NODES} nodes.");
        foreach (var node in Nodes) node.Validate();
        foreach (var kind in new[] { NodeKind.Start, NodeKind.Implement, NodeKind.Finish })
            if (Nodes.Count(n => n.Kind == kind) != 1)
                throw new ArgumentException($"Place exactly one {kind} node.");

        var map = Nodes.ToDictionary(n => n.Id);
        if (Links.Any(l => !map.ContainsKey(l.From) || !map.ContainsKey(l.To)))
            throw new ArgumentException("A connection points to a missing node.");
        var joins = new HashSet<int>();
        foreach (var node in Nodes)
        {
            var next = Targets(node.Id);
            var incoming = Links.Where(l => l.To == node.Id).ToArray();
            if (node.Kind == NodeKind.Start && incoming.Length != 0)
                throw new ArgumentException("Start cannot have incoming connections.");
            if (node.Kind == NodeKind.Release &&
                incoming.Any(l => l.Failure || map[l.From].Kind != NodeKind.Approval))
                throw new ArgumentException("Connect release only to an approval's success output.");
            if (node.Kind == NodeKind.Parallel)
            {
                if (next.Length is < MIN_BRANCHES or > MAX_BRANCHES)
                    throw new ArgumentException($"Connect {MIN_BRANCHES} to {MAX_BRANCHES} read-only branches.");
                var exits = next.SelectMany(n => Targets(n.Id)).Distinct().ToArray();
                if (next.Any(n => n.Kind is not (NodeKind.Agent or NodeKind.Check) ||
                    n.Profile!.Access != ProfileAccess.ReadOnly || Links.Count(l => l.To == n.Id) != 1 ||
                    Links.Any(l => l.From == n.Id && l.Failure)) ||
                    exits.Length != 1 || exits[0].Kind != NodeKind.Join ||
                    Links.Count(l => l.To == exits[0].Id) != next.Length)
                    throw new ArgumentException("Parallel branches must be read-only agents or checks with one " +
                        "shared Join. Route failures from Join.");
                joins.Add(exits[0].Id);
            }
            else if (next.Length != (node.Kind == NodeKind.Finish ? 0 : 1))
                throw new ArgumentException($"Check the success connection on {node.Label}.");
            var failures = Targets(node.Id, true);
            if (failures.Length > 1 || failures.Length == 1 && (!GraphNode.CanFail(node.Kind) || node.Retries == 0))
                throw new ArgumentException($"Check the failure route and retries for {node.Label}.");
        }
        if (Nodes.Any(n => n.Kind == NodeKind.Join && !joins.Contains(n.Id)))
            throw new ArgumentException("Each Join needs a Parallel group.");

        var entry = Nodes.Single(n => n.Kind == NodeKind.Start);
        if (Reach(entry, true).Count != Nodes.Length) throw new ArgumentException("Connect all nodes to Start.");
        if (!Reach(entry, false).Any(n => n.Kind == NodeKind.Implement))
            throw new ArgumentException("The successful route must include implementation.");
        var complete = new HashSet<int>();
        var visiting = new HashSet<int>();
        foreach (var node in Nodes) Visit(node);
        void Visit(GraphNode node)
        {
            if (complete.Contains(node.Id)) return;
            if (!visiting.Add(node.Id)) throw new ArgumentException("Use only failure connections for loops.");
            foreach (var next in Targets(node.Id)) Visit(next);
            visiting.Remove(node.Id);
            complete.Add(node.Id);
        }
    }

    /// <summary>
    /// Resolves destinations in stable diagram order.
    /// </summary>
    /// <param name="id">
    /// Origin identifier.
    /// </param>
    /// <param name="failure">
    /// Select failure transitions.
    /// </param>
    public GraphNode[] Targets(int id, bool failure = false) =>
        Links.Where(l => l.From == id && l.Failure == failure).Select(l => Nodes.Single(n => n.Id == l.To)).ToArray();

    /// <summary>
    /// Counts all agents on the normal continuation, including parallel branches.
    /// </summary>
    /// <param name="start">
    /// Operation at which execution begins.
    /// </param>
    public int TurnsFrom(GraphNode start) => Reach(start, false).Count(n => GraphNode.UsesAgent(n.Kind));

    private HashSet<GraphNode> Reach(GraphNode start, bool includeFailures)
    {
        var seen = new HashSet<GraphNode>();
        var pending = new Stack<GraphNode>();
        pending.Push(start);
        while (pending.TryPop(out var node))
        {
            if (!seen.Add(node)) continue;
            foreach (var next in Targets(node.Id)) pending.Push(next);
            if (includeFailures)
                foreach (var next in Targets(node.Id, true)) pending.Push(next);
        }
        return seen;
    }

    /// <inheritdoc/>
    public bool Equals(WorkflowGraph? other) => other != null &&
        Nodes.SequenceEqual(other.Nodes) && Links.SequenceEqual(other.Links);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as WorkflowGraph);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Nodes.Length, Links.Length);

    public required ImmutableArray<GraphNode> Nodes { get; init; }
    public required ImmutableArray<GraphLink> Links { get; init; }

    public const int MAX_NODES = 48;
    private const int MIN_BRANCHES = 2;
    private const int MAX_BRANCHES = 6;
}
