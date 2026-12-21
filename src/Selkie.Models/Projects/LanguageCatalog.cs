using System.Collections.Immutable;

namespace Selkie.Models.Projects;

/// <summary>
/// Provides the ordered list of language defaults used when creating or editing a project.
/// </summary>
public static class LanguageCatalog
{
    public static ImmutableArray<LanguageProfile> Presets { get; } =
    [
        new(),
        new()
        {
            Language = "Custom", Preset = "PowerShell", Restore = "", Build = "", Test = "", Run = "", Package = ""
        }
    ];
}
