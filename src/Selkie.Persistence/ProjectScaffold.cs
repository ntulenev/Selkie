using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Writes only embedded starter files into a newly allocated staging directory.
/// </summary>
internal static class ProjectScaffold
{
    internal static async Task WriteAsync(string folder, ProjectSetup setup, CancellationToken token)
    {
        var profile = setup.Profile();
        var key = profile.Language == ".NET" ? "dotnet" : profile.Language;
        var prefix = $"Starter/{key}/";
        var assembly = typeof(ProjectScaffold).Assembly;
        var files = assembly.GetManifestResourceNames()
            .Where(s => s.Replace('\\', '/').StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (files.Length == 0) throw new InvalidDataException("Missing starter resources.");
        foreach (var file in files)
        {
            var name = file[prefix.Length..];
            using var reader = new StreamReader(assembly.GetManifestResourceStream(file)!);
            var contents = await reader.ReadToEndAsync(token);
            if (setup.Template.Contains("Console"))
            {
                if (name.EndsWith("Program.cs")) contents = "Console.WriteLine(Status.Read());\n";
                if (name.EndsWith("App.csproj")) contents = contents.Replace("Sdk.Web", "Sdk");
            }
            await Write(name, contents);
        }
        await Write(".gitignore", "bin/\nobj/\ndist/\ntarget/\nnode_modules/\n.env\n.venv/\n__pycache__/\n" +
            ".pytest_cache/\n*.db\nTestResults/\nprototype.exe\n");
        await Write("README.md", $"# Local prototype\n\n{setup.Template}\n\nBuild, test and run\n\n" +
            $"    {profile.Build}\n    {profile.Test}\n    {profile.Run}\n");
        await Write("AGENTS.md", "# Development plan\n\n" + setup.Brief() +
            "\n\nKeep credentials outside the checkout. Add automated tests for each user flow.\n");
        if (setup.Docker)
            await Write("compose.yaml", setup.Database == "SQL Server" ? SqlServer : Postgres);

        Task Write(string name, string text)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return File.WriteAllTextAsync(path, text, token);
        }
    }

    private const string Postgres = """
        services:
          db:
            image: postgres:17
            ports: ["127.0.0.1:5432:5432"]
            environment:
              POSTGRES_PASSWORD: ${DB_PASSWORD:?Set DB_PASSWORD}
        """;
    private const string SqlServer = """
        services:
          db:
            image: mcr.microsoft.com/mssql/server:2022-latest
            ports: ["127.0.0.1:1433:1433"]
            environment:
              ACCEPT_EULA: ${ACCEPT_EULA:?Review licensing before use}
              MSSQL_SA_PASSWORD: ${DB_PASSWORD:?Set DB_PASSWORD}
        """;
}
