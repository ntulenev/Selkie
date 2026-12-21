namespace Selkie.Models.Projects;

/// <summary>
/// Describes one component and its trusted Windows commands independently of the host application.
/// </summary>
public sealed record LanguageProfile
{
    internal void Validate()
    {
        if (new[] { Language, Preset, Folder, Restore, Build, Test, Run, Package, DependsOn, Symbols }
            .Any(s => s == null || s.Length > MaxCommand || s.Any(char.IsControl)))
            throw new ArgumentException("Profile values must be single lines of at most 1,000 characters.");
        if (string.IsNullOrWhiteSpace(Language) || string.IsNullOrWhiteSpace(Preset) ||
            Language.Length > NameLimit || Preset.Length > NameLimit)
            throw new ArgumentException("Choose a language and toolchain.");
        if (!LanguageCatalog.Presets.Any(p => p.Language == Language && p.Preset == Preset))
            throw new ArgumentException("Unsupported language or toolchain. Use Custom for other tools.");
        if (Folder != "." && (Folder.Contains('\\') || Folder.Contains(',') ||
            Folder.Split('/').Any(s => string.IsNullOrWhiteSpace(s) || s != s.Trim() ||
                s.Equals(".git", StringComparison.OrdinalIgnoreCase) || s.EndsWith('.') || s.IndexOfAny([':', '*', '?', '"', '<', '>', '|']) >= 0)))
            throw new ArgumentException("Use a relative component folder like services/api or . for the root.");
    }

    internal IEnumerable<string> Dependencies() =>
        DependsOn.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string Language { get; init; } = ".NET";
    public string Preset { get; init; } = "SDK";
    public string Folder { get; init; } = ".";
    public string DependsOn { get; init; } = "";
    public string Restore { get; init; } = "dotnet restore";
    public string Build { get; init; } = "dotnet build --nologo";
    public string Test { get; init; } = "dotnet test --nologo";
    public string Run { get; init; } = "dotnet run";
    public string Package { get; init; } = "dotnet publish -c Release";
    public string Symbols { get; init; } = "";
    private const int NameLimit = 64;
    private const int MaxCommand = 1000;
}
