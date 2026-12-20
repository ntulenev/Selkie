using System.Collections.Immutable;

namespace Selkie.Models.Projects;

/// <summary>
/// One visible execution model and its provider-specific reasoning choices.
/// </summary>
/// <param name="Id">
/// Value accepted when starting a session.
/// </param>
/// <param name="Label">
/// Friendly model name.
/// </param>
/// <param name="Efforts">
/// Supported effort identifiers in provider order.
/// </param>
/// <param name="DefaultEffort">
/// Suggested effort for this model.
/// </param>
/// <param name="IsDefault">
/// Whether Codex selects the model by default.
/// </param>
public sealed record AgentModel(string Id, string Label, ImmutableArray<string> Efforts,
    string DefaultEffort, bool IsDefault);
