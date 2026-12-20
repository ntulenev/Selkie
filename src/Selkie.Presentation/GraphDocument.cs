using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Selkie.Models.Workflows;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace Selkie.Presentation;

/// <summary>
/// Portable, versioned visual template without task identity, authorizations or execution history.
/// </summary>
public sealed class GraphDocument
{
    /// <summary>
    /// Writes a validated visual template in the selected format.
    /// </summary>
    /// <param name="workflow">
    /// Snapshot to serialize.
    /// </param>
    /// <param name="yaml">
    /// Selects YAML instead of JSON.
    /// </param>
    public static string Write(Workflow workflow, bool yaml)
    {
        workflow.Validate();
        var graph = workflow.Graph ?? throw new ArgumentException("Choose a visual workflow.");
        var file = new GraphDocument
        {
            Version = CURRENT, Name = workflow.Name, Turns = workflow.Turns, Minutes = workflow.Minutes,
            Retries = workflow.Retries, Nodes = graph.Nodes.ToArray(), Links = graph.Links.ToArray()
        };
        var text = yaml ? new SerializerBuilder().DisableAliases().Build().Serialize(file)
            : JsonSerializer.Serialize(file, _json);
        CheckSize(text);
        return text;
    }

    /// <summary>
    /// Loads a single data-only document and validates every route before the editor accepts it.
    /// </summary>
    /// <param name="text">
    /// UTF-8 document content.
    /// </param>
    /// <param name="yaml">
    /// Whether to parse YAML.
    /// </param>
    public static Workflow Read(string text, bool yaml)
    {
        CheckSize(text);
        if (yaml) CheckYaml(text);
        var file = yaml
            ? new DeserializerBuilder().WithDuplicateKeyChecking().Build().Deserialize<GraphDocument>(text)
            : JsonSerializer.Deserialize<GraphDocument>(text, _json);
        if (file?.Version != CURRENT || file.Nodes == null || file.Links == null)
            throw new InvalidDataException("Unsupported or incomplete workflow document.");
        var graph = new WorkflowGraph { Nodes = [.. file.Nodes], Links = [.. file.Links] };
        graph.Validate();
        var result = new Workflow
        {
            Name = file.Name, Minutes = file.Minutes, Turns = file.Turns, Retries = file.Retries, Graph = graph,
            Developer = graph.Nodes.Single(n => n.Kind == NodeKind.Implement).Profile!
        };
        result.Validate();
        return result;
    }

    private static void CheckSize(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > MAX_BYTES)
            throw new InvalidDataException("The workflow exceeds 1 MiB.");
    }

    private static void CheckYaml(string text)
    {
        var parser = new Parser(new StringReader(text));
        var depth = 0;
        var documents = 0;
        while (parser.MoveNext())
        {
            if (parser.Current is AnchorAlias or NodeEvent { Anchor.IsEmpty: false } or NodeEvent { Tag.IsEmpty: false }
                || parser.Current is DocumentStart && ++documents > 1)
                throw new InvalidDataException("Use one YAML document without aliases, anchors or tags.");
            if (parser.Current is MappingStart or SequenceStart && ++depth > MAX_DEPTH)
                throw new InvalidDataException("Workflow exceeds the nesting limit.");
            if (parser.Current is MappingEnd or SequenceEnd) depth--;
        }
    }

    public int Version { get; set; }
    public string Name { get; set; } = "";
    public int Minutes { get; set; }
    public int Turns { get; set; }
    public int Retries { get; set; }
    public GraphNode[] Nodes { get; set; } = [];
    public GraphLink[] Links { get; set; } = [];

    public const int MAX_BYTES = 1048576;
    private const int CURRENT = 1;
    private const int MAX_DEPTH = 16;
    private static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true, MaxDepth = MAX_DEPTH, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() }
    };
}
