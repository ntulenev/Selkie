using Selkie.Models.Board;
using Microsoft.CodeAnalysis;
using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Selkie.Core;

/// <summary>
/// Inventories a bounded sample of tracked sources without evaluating MSBuild or loading assemblies.
/// </summary>
internal static class ProjectSurvey
{
    internal static string Describe(string root, string[] paths, string goal, CancellationToken token)
    {
        var projects = new SortedSet<string>();
        var entities = new SortedSet<string>();
        var routes = new SortedSet<string>();
        var findings = new SortedSet<string>();
        var terms = ProjectContext.Words(goal);
        var inspected = 0;
        var skipped = 0;
        var candidates = paths.Where(ProjectContext.IsSource)
            .Where(p => SourceMap.Indexable(p) || ProjectContext.Manifest(p) ||
                Path.GetExtension(p).ToLowerInvariant() is ".csproj" or ".sln" or ".slnx")
            .OrderByDescending(p => !SourceMap.Indexable(p))
            .ThenByDescending(p => ProjectContext.Words(p).Count(terms.Contains)).ToArray();
        foreach (var path in candidates.Take(MaxFiles))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!SourceMap.Safe(root, path)) { skipped++; continue; }
                using var input = File.OpenRead(Path.Combine(root, path));
                if (input.Length > MaxBytes) { skipped++; continue; }
                using var reader = new StreamReader(input);
                var text = reader.ReadToEnd();
                inspected++;
                if (path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                {
                    if (text.Contains("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)) { skipped++; continue; }
                    var doc = XDocument.Parse(text);
                    var dependencies = doc.Descendants().Where(n => n.Name.LocalName == "ProjectReference")
                        .Select(n => Path.GetFileNameWithoutExtension((string?)n.Attribute("Include")))
                        .Where(name => !string.IsNullOrEmpty(name));
                    projects.Add($"{path} → {string.Join(", ", dependencies.DefaultIfEmpty("no project references"))}");
                    continue;
                }
                if (!SourceMap.Indexable(path)) { projects.Add(path); continue; }
                if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                {
                    if (text.Contains("TODO", StringComparison.OrdinalIgnoreCase)) findings.Add($"TODO · {path}");
                    continue;
                }
                var tree = CSharpSyntaxTree.ParseText(text, cancellationToken: token);
                var syntax = tree.GetCompilationUnitRoot(token);
                if (tree.GetText(token).Lines.Count > LongFile) findings.Add($"Large file · {path}");
                if (syntax.DescendantTrivia().Any(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia) &&
                    t.ToString().Contains("TODO", StringComparison.OrdinalIgnoreCase))) findings.Add($"TODO · {path}");
                foreach (var method in syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (method.Expression is not MemberAccessExpressionSyntax access) continue;
                    var name = access.Name.Identifier.ValueText;
                    if (name is "MapGet" or "MapPost" or "MapDelete" or "MapPut" or "MapPatch" or "MapGroup" &&
                        method.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax route)
                        routes.Add($"{name} {route.Token.ValueText} · {path}");
                }
                foreach (var attr in syntax.DescendantNodes().OfType<AttributeSyntax>())
                {
                    if (attr.Name.ToString() is "Route" or "HttpGet" or "HttpPost" or "HttpPut" or "HttpDelete"
                        or "HttpPatch" or "McpServerTool") routes.Add($"{attr} · {path}");
                }
                foreach (var type in syntax.DescendantNodes().OfType<ClassDeclarationSyntax>())
                {
                    var context = type.Identifier.ValueText;
                    foreach (var prop in type.Members.OfType<PropertyDeclarationSyntax>())
                        if (prop.Type is GenericNameSyntax { Identifier.ValueText: "DbSet" } set)
                            entities.Add($"{context} → {prop.Identifier.ValueText} → {set.TypeArgumentList.Arguments}");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                skipped++;
            }
        }
        var result = new StringBuilder($"# Repository survey\n\nRead {inspected} of {candidates.Length} candidates. " +
            $"Skipped {skipped} during inspection. Static hints only. Up to {MaxRows} rows per section.\n");
        Section("Solutions and project dependencies", projects);
        Section("API routes and MCP tools", routes);
        Section("EF Core context → set → entity", entities);
        Section("Maintainability review candidates", findings);
        if (!string.IsNullOrWhiteSpace(goal) || candidates.Any(p => SourceMap.Indexable(p) && !p.EndsWith(".cs")))
            result.AppendLine(SourceMap.Describe(root, paths, goal, token));
        return result.ToString();

        void Section(string title, SortedSet<string> rows)
        {
            result.AppendLine($"\n## {title} ({rows.Count})");
            foreach (var row in rows.Take(MaxRows)) result.AppendLine("- " + TextPreview.Prefix(row, MaxLine));
        }
    }

    private const int MaxFiles = 600;
    private const int MaxRows = 60;
    private const int MaxLine = 240;
    private const int MaxBytes = 192 * 1024;
    private const int LongFile = 500;
}
