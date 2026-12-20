using System.Text.Json.Nodes;
using Selkie.Models.Board;

namespace Selkie.Codex;

/// <summary>
/// Reads optional App Server telemetry without making it a prerequisite for execution.
/// </summary>
internal static class Telemetry
{
    internal static TokenCounts? Tokens(JsonNode? value)
    {
        if (value is not JsonObject data ||
            Number(data["inputTokens"]) is not { } input || Number(data["outputTokens"]) is not { } output ||
            Number(data["cachedInputTokens"]) is not { } cached ||
            Number(data["reasoningOutputTokens"]) is not { } reasoning ||
            Number(data["totalTokens"]) is not { } total) return null;
        return new TokenCounts
        {
            Input = input, Output = output, Cached = cached, Reasoning = reasoning, Total = total
        };
    }

    internal static IReadOnlyList<RateWindow> Limits(JsonNode? value)
    {
        var result = new List<RateWindow>();
        if (value is not JsonObject limits) return result;
        foreach (var key in new[] { "primary", "secondary" })
        {
            if (limits[key] is not JsonObject window || Number(window["usedPercent"]) is not { } used ||
                used > int.MaxValue) continue;
            var reset = Number(window["resetsAt"]);
            var duration = Number(window["windowDurationMins"]);
            result.Add(new RateWindow
            {
                UsedPercent = (int)used,
                Minutes = duration <= int.MaxValue ? (int?)duration : null,
                Resets = reset <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
                    ? DateTimeOffset.FromUnixTimeSeconds(reset.Value) : null
            });
        }
        return result;
    }

    private static long? Number(JsonNode? value) =>
        value is JsonValue field && field.TryGetValue<long>(out var number) && number >= 0 ? number : null;
}
