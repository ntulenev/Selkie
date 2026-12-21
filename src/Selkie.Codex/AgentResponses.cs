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
            var rows = JsonSerializer.Deserialize<ImmutableArray<ProposedTask>>(answer[start..(end + 1)], _plan);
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

    private const int VERDICT_FIELDS = 2;
    private static readonly JsonSerializerOptions _plan = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, RespectNullableAnnotations = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict
    };
}
