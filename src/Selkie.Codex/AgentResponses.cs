using System.Collections.Immutable;
using System.Text.Json;
using Selkie.Abstractions;
using Selkie.Models.Ideas;

namespace Selkie.Codex;

/// <summary>
/// Decodes Codex plans and strictly checks the independent review schema.
/// </summary>
public sealed class AgentResponses : IAgentResponses
{
    /// <inheritdoc/>
    public IReadOnlyList<ProposedTask> ReadPlan(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var start = answer.IndexOf('[');
        var end = answer.LastIndexOf(']');
        if (start < 0 || end <= start) throw new InvalidDataException("No task array returned. Try generating again.");
        try
        {
            var rows = JsonSerializer.Deserialize<ImmutableArray<ProposedTask>>(answer[start..(end + 1)], _structured);
            if (rows.IsDefaultOrEmpty || rows.Length > IdeaDraft.MAX_TASKS)
                throw new InvalidDataException($"Generate between 1 and {IdeaDraft.MAX_TASKS} tasks.");
            if (rows.Any(row => row == null || string.IsNullOrWhiteSpace(row.Title) || row.DependsOn.IsDefault))
                throw new InvalidDataException("Invalid task proposal. Check the titles and prerequisites.");
            return rows;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid task proposal. Try generating again.", error);
        }
    }

    /// <inheritdoc/>
    public ReviewVerdict? ReadVerdict(string answer)
    {
        try
        {
            using var json = JsonDocument.Parse(answer);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != VERDICT_FIELDS ||
                !root.TryGetProperty("passed", out var passed) ||
                passed.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                !root.TryGetProperty("summary", out var summary) || summary.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(summary.GetString())) return null;
            return new ReviewVerdict(passed.GetBoolean(), summary.GetString()!);
        }
        catch (JsonException) { return null; }
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string>? ReadAssignments(string answer)
    {
        const string fence = "```";
        var text = answer.Trim();
        if (text.StartsWith(fence, StringComparison.Ordinal))
        {
            var first = text.IndexOf('\n');
            var last = text.LastIndexOf('\n');
            if (first < 0 || last <= first || text[(last + 1)..].Trim() != fence) return null;
            var language = text[fence.Length..first].Trim();
            if (language.Length != 0 && !language.Equals("json", StringComparison.OrdinalIgnoreCase)) return null;
            text = text[(first + 1)..last];
        }
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(text, _structured); }
        catch (JsonException) { return null; }
    }

    private const int VERDICT_FIELDS = 2;
    private static readonly JsonSerializerOptions _structured = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, RespectNullableAnnotations = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict
    };
}
