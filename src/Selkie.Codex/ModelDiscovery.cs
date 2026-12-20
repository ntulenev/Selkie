using System.Text.Json.Nodes;
using Selkie.Models.Projects;

namespace Selkie.Codex;

/// <summary>
/// Loads all picker-visible models and resolves the local CLI defaults.
/// </summary>
/// <param name="reader">
/// Server output.
/// </param>
/// <param name="writer">
/// Server input.
/// </param>
internal sealed class ModelDiscovery(TextReader reader, TextWriter writer)
    : AppServerSession<IReadOnlyList<AgentModel>>(reader, writer)
{
    internal override async Task<IReadOnlyList<AgentModel>> RunAsync(CancellationToken token)
    {
        await InitializeAsync(token);
        var models = new List<AgentModel>();
        var pages = new HashSet<string>();
        string? cursor = null;
        do
        {
            var page = await CallAsync("model/list", new { cursor, includeHidden = false }, token);
            foreach (var choice in page["data"]!.AsArray())
            {
                if (choice == null || choice["hidden"]?.GetValue<bool>() == true) continue;
                var id = choice["model"]?.ToString() ?? choice["id"]?.ToString();
                if (string.IsNullOrWhiteSpace(id) || models.Any(m => m.Id == id)) continue;
                var levels = choice["supportedReasoningEfforts"] as JsonArray ?? [];
                var efforts = levels.Select(e => e?["reasoningEffort"]?.ToString())
                    .OfType<string>().Where(e => e.Length > 0).Distinct();
                models.Add(new AgentModel(id, choice["displayName"]?.ToString() ?? id, [.. efforts],
                    choice["defaultReasoningEffort"]?.ToString() ?? "", choice["isDefault"]?.GetValue<bool>() == true));
            }
            cursor = page["nextCursor"]?.ToString();
            if (cursor != null && !pages.Add(cursor)) throw new InvalidDataException("Repeated model list page.");
        } while (!string.IsNullOrEmpty(cursor));

        if (models.Count == 0) throw new InvalidDataException("Codex returned no visible models.");
        try
        {
            var config = (await CallAsync("config/read", new { includeLayers = false }, token))["config"];
            var configured = config?["model"]?.ToString();
            var effort = config?["model_reasoning_effort"]?.ToString();
            var selected = models.FirstOrDefault(m => m.Id == configured) ?? models.FirstOrDefault(m => m.IsDefault);
            return models.Select(m => m with
            {
                IsDefault = m == selected,
                DefaultEffort = m == selected && effort != null && m.Efforts.Contains(effort)
                    ? effort : m.DefaultEffort
            }).ToArray();
        }
        catch (IOException)
        {
            // Older providers may expose the catalogue without exposing their configuration.
            return models;
        }
    }
}
