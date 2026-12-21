namespace Selkie.Models.Projects;

/// <summary>
/// Captures a reviewed local starter and the optional work to queue after initialization.
/// </summary>
public sealed record ProjectSetup
{
    /// <summary>
    /// Rejects unknown templates or incomplete project requirements.
    /// </summary>
    public void Validate()
    {
        if (Docker && Database is not ("PostgreSQL" or "SQL Server"))
            throw new ArgumentException("Choose PostgreSQL or SQL Server for Docker Compose.");
        if (!Templates.Contains(Template) || !Databases.Contains(Database) || !Identity.Contains(Authentication) ||
            !Designs.Contains(Architecture) || Goal == null || Goal.Length > MaxGoal)
            throw new ArgumentException("Choose a supported starter and a goal of at most 4,000 characters.");
    }

    /// <summary>
    /// Supplies reproducible commands matching the generated manifest.
    /// </summary>
    public LanguageProfile Profile()
    {
        Validate();
        var key = Template.Split(' ')[0];
        var profile = LanguageCatalog.Presets.First(p => p.Language == key);
        return key switch
        {
            ".NET" => profile with { Run = "dotnet run --project src/App.csproj",
                Package = "dotnet publish src/App.csproj -c Release -o dist" },
            "Java" => profile with { Run = "java -cp target/classes App" },
            "Node.js" => profile with { Run = "npm.cmd start" },
            "Python" => profile with { Run = "python main.py" },
            _ => profile
        };
    }

    /// <summary>
    /// Describes requested follow-up work without claiming that authentication or storage is already implemented.
    /// </summary>
    public string Brief() => $"{Template} · {Architecture} · storage {Database} · authentication {Authentication}" +
        (Frontend ? " · React with TypeScript" : "") + "\n" + Goal.Trim();

    public string Template { get; init; } = Templates[0];
    public string Database { get; init; } = Databases[0];
    public string Architecture { get; init; } = Designs[0];
    public string Authentication { get; init; } = Identity[0];
    public string Goal { get; init; } = "";
    public bool Frontend { get; init; }
    public bool Docker { get; init; }
    public bool Plan { get; init; } = true;
    public bool Verify { get; init; }

    public static IReadOnlyList<string> Templates { get; } =
        [".NET Minimal API · xUnit", ".NET Console · xUnit", "Java Maven · JUnit", "Node.js HTTP · node:test",
         "Python HTTP · pytest", "Go HTTP · go test", "Rust CLI · Cargo"];
    public static IReadOnlyList<string> Databases { get; } = ["None", "SQLite", "PostgreSQL", "SQL Server"];
    public static IReadOnlyList<string> Identity { get; } = ["None", "JWT bearer", "OpenID Connect"];
    public static IReadOnlyList<string> Designs { get; } = ["Simple", "Clean Architecture", "Modular monolith"];
    private const int MaxGoal = 4000;
}
