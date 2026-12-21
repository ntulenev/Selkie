using System.IO;
using Selkie.Models.Projects;

namespace Selkie.App.Hosting;

/// <summary>
/// Suggests installed presets from filenames. Repository contents cannot supply command text.
/// </summary>
internal static class LanguageDetection
{
    internal static IEnumerable<LanguageProfile> Detect(string root)
    {
        foreach (var group in CheckoutFiles.Files(root).GroupBy(p => Path.GetDirectoryName(p) ?? ""))
        {
            var names = group.Select(p => Path.GetFileName(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var folder = group.Key.Length == 0 ? "." : group.Key.Replace('\\', '/');
            if (names.Any(n => _dotnet.Contains(Path.GetExtension(n)))) yield return Pick("SDK");
            if (names.Contains("pom.xml")) yield return Pick("Maven", "mvn.cmd", "mvnw.cmd");
            if (names.Contains("build.gradle") || names.Contains("build.gradle.kts"))
                yield return Pick("Gradle", "gradle.bat", "gradlew.bat");
            if (names.Contains("package.json"))
                yield return Pick(names.Contains("pnpm-lock.yaml") ? "pnpm" : "npm");
            if (names.Contains("manage.py")) yield return Pick("Django");
            else if (names.Contains("uv.lock")) yield return Pick("uv");
            else if (names.Overlaps(["pyproject.toml", "requirements.txt", "main.py", "pytest.ini"]))
                yield return Pick("pytest");
            if (names.Contains("Cargo.toml")) yield return Pick("Cargo");
            if (names.Contains("go.mod")) yield return Pick("Go modules");

            LanguageProfile Pick(string preset, string? program = null, string? wrapper = null)
            {
                var profile = LanguageCatalog.Presets.Single(p => p.Preset == preset) with { Folder = folder };
                if (wrapper == null || program == null || !names.Contains(wrapper)) return profile;
                string Local(string script) => script.Replace(program, @".\" + wrapper);
                return profile with
                {
                    Restore = Local(profile.Restore), Build = Local(profile.Build), Test = Local(profile.Test),
                    Run = Local(profile.Run), Package = Local(profile.Package)
                };
            }
        }
    }

    private static readonly HashSet<string> _dotnet = new(StringComparer.OrdinalIgnoreCase)
        { ".sln", ".slnx", ".csproj", ".fsproj", ".vbproj" };
}
