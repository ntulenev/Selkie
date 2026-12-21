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
            Language = "Java", Preset = "Maven",
            Restore = "mvn.cmd dependency:go-offline", Build = "mvn.cmd compile",
            Test = "mvn.cmd test", Run = "mvn.cmd spring-boot:run",
            Package = "mvn.cmd package"
        },
        new()
        {
            Language = "Java", Preset = "Gradle",
            Restore = "gradle.bat dependencies", Build = "gradle.bat classes",
            Test = "gradle.bat test --rerun-tasks", Run = "gradle.bat bootRun",
            Package = "gradle.bat assemble"
        },
        new()
        {
            Language = "Node.js", Preset = "npm",
            Restore = "npm.cmd install", Build = "npm.cmd run build",
            Test = "npm.cmd test", Run = "npm.cmd run dev",
            Package = "npm.cmd pack"
        },
        new()
        {
            Language = "Node.js", Preset = "pnpm",
            Restore = "pnpm.cmd install", Build = "pnpm.cmd run build",
            Test = "pnpm.cmd test", Run = "pnpm.cmd run dev",
            Package = "pnpm.cmd pack"
        },
        new()
        {
            Language = "Custom", Preset = "PowerShell", Restore = "", Build = "", Test = "", Run = "", Package = ""
        }
    ];
}
