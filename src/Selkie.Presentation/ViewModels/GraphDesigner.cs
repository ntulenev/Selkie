using Selkie.Models.Workflows;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Isolated visual template draft. Only validated snapshots reach the task picker.
/// </summary>
public sealed class GraphDesigner
{
    internal GraphDesigner(IWorkspaceLibrary library)
    {
        _library = library;
        Load(Templates.FirstOrDefault() ?? GraphTemplates.Create().Last());
    }

    /// <summary>
    /// Loads a template as a private draft.
    /// </summary>
    /// <param name="workflow">
    /// Validated visual workflow to copy.
    /// </param>
    public void Load(Workflow workflow)
    {
        workflow.Validate();
        var graph = workflow.Graph ?? throw new ArgumentException("Choose a visual workflow.");
        Nodes = graph.Nodes.ToList();
        Links = graph.Links.ToList();
        Original = Templates.FirstOrDefault(w => ReferenceEquals(w, workflow));
        Name = workflow.Name;
        Minutes = workflow.Minutes;
        Turns = workflow.Turns;
        Retries = workflow.Retries;
    }

    /// <summary>
    /// Adds an operation at a canvas location.
    /// </summary>
    /// <param name="kind">
    /// Operation selected from the palette.
    /// </param>
    /// <param name="x">
    /// Horizontal offset.
    /// </param>
    /// <param name="y">
    /// Vertical offset.
    /// </param>
    public GraphNode Add(NodeKind kind, int x, int y)
    {
        if (Nodes.Count >= WorkflowGraph.MAX_NODES) throw new ArgumentException("Node limit reached.");
        var role = GraphNode.UsesAgent(kind) ? Profiles.FirstOrDefault(p =>
            kind is NodeKind.Agent or NodeKind.Implement || p.Access == ProfileAccess.ReadOnly) : null;
        var id = 1;
        while (Nodes.Any(n => n.Id == id)) id++;
        var node = new GraphNode { Id = id, X = x, Y = y, Kind = kind, Label = kind.ToString(), Profile = role };
        Nodes.Add(node);
        return node;
    }

    /// <summary>
    /// Connects ports, replacing a single destination or adding another parallel branch.
    /// </summary>
    /// <param name="link">
    /// Source, output and destination.
    /// </param>
    public void Connect(GraphLink link)
    {
        var source = Nodes.Single(n => n.Id == link.From);
        var target = Nodes.Single(n => n.Id == link.To);
        if (source.Kind == NodeKind.Finish || target.Kind == NodeKind.Start ||
            link.Failure && !GraphNode.CanFail(source.Kind) || !link.Failure && link.From == link.To)
            throw new ArgumentException("Choose a compatible output and input.");
        if (source.Kind != NodeKind.Parallel)
            Links.RemoveAll(l => l.From == link.From && l.Failure == link.Failure);
        if (!Links.Contains(link)) Links.Add(link);
    }

    /// <summary>
    /// Removes an operation and its incident links.
    /// </summary>
    /// <param name="id">
    /// Node identifier.
    /// </param>
    public void Remove(int id)
    {
        Nodes.RemoveAll(n => n.Id == id);
        Links.RemoveAll(l => l.From == id || l.To == id);
    }

    /// <summary>
    /// Validates and freezes the current draft.
    /// </summary>
    public Workflow Snapshot()
    {
        var graph = new WorkflowGraph { Nodes = [.. Nodes], Links = [.. Links] };
        graph.Validate();
        var flow = new Workflow
        {
            Name = Name.Trim(), Developer = Nodes.Single(n => n.Kind == NodeKind.Implement).Profile!,
            Graph = graph, Retries = Retries, Turns = Turns, Minutes = Minutes
        };
        flow.Validate();
        return flow;
    }

    /// <summary>
    /// Saves the draft as a new template or replaces the loaded template.
    /// </summary>
    /// <param name="copy">
    /// Always insert a new template when true.
    /// </param>
    public async Task SaveAsync(bool copy)
    {
        var value = Snapshot();
        var list = Templates.ToList();
        if (!copy && Original != null) list.Remove(Original);
        if (list.Any(w => string.Equals(w.Name, value.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a unique template name.");
        list.Add(value);
        await Persist(list);
        Load(value);
    }

    /// <summary>
    /// Removes the selected library entry while leaving previously queued snapshots intact.
    /// </summary>
    public async Task DeleteAsync()
    {
        var list = Templates.ToList();
        if (Original == null || !list.Remove(Original)) return;
        await Persist(list);
        Load(list.FirstOrDefault() ?? GraphTemplates.Create().Last());
    }

    private async Task Persist(List<Workflow> list)
    {
        var old = _library.Data.VisualWorkflows;
        _library.Data.VisualWorkflows = list;
        try { await _library.SaveAsync(); }
        catch
        {
            _library.Data.VisualWorkflows = old;
            throw;
        }
    }

    public IReadOnlyList<Workflow> Templates => _library.Data.VisualWorkflows;
    public IEnumerable<AgentProfile> Profiles => _library.Data.Agents.Profiles
        .Concat(Nodes.Select(n => n.Profile).OfType<AgentProfile>()).Distinct();
    public Workflow? Original { get; private set; }
    public string Name { get; set; } = "";
    public int Minutes { get; set; }
    public int Turns { get; set; }
    public int Retries { get; set; }
    public List<GraphNode> Nodes { get; private set; } = [];
    public List<GraphLink> Links { get; private set; } = [];

    private readonly IWorkspaceLibrary _library;
}
