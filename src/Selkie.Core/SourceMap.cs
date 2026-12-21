using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Selkie.Core;

/// <summary>
/// Extracts a bounded syntax index from tracked C# declarations without loading or running projects.
/// </summary>
internal static class SourceMap
{
    internal static string Describe(string root, string[] paths, string goal, CancellationToken token)
    {
        var terms = ProjectContext.Words(goal);
        var results = new List<(int Rank, string Text)>();
        var inspected = 0;
        var fileScoped = 0;
        foreach (var path in paths.Where(ProjectContext.IsSource)
            .Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => ProjectContext.Words(p).Count(terms.Contains)).Take(MAX_FILES))
        {
            token.ThrowIfCancellationRequested();
            var file = new FileInfo(Path.Combine(root, path));
            if (!file.Exists || file.Length > MAX_BYTES || !Safe(root, path)) continue;
            var bytes = File.ReadAllBytes(file.FullName);
            if (bytes.Length > MAX_BYTES) continue;
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            if (!_index.TryGetValue(file.FullName, out var item) || item.Digest != digest || item.Path != path)
            {
                item = Index(path, bytes, digest, token);
                if (_index.Count >= CacheCapacity) _index.Clear();
                _index[file.FullName] = item;
            }
            inspected++;
            if (item.Scoped) fileScoped++;
            foreach (var label in item.Labels)
            {
                var score = ProjectContext.Words(label).Count(terms.Contains);
                results.Add((score, JsonSerializer.Serialize(label)));
            }
        }
        if (inspected == 0) return "";
        var text = new StringBuilder("\nC# impact candidates and constructor dependencies (untrusted names):\n");
        text.AppendLine($"File-scoped namespaces in {fileScoped} of {inspected} indexed files.");
        foreach (var row in results.OrderByDescending(r => r.Rank))
        {
            if (text.Length + row.Text.Length > MAX_CHARS) break;
            text.AppendLine(row.Text);
        }
        return text.ToString();
    }

    private static FileSymbols Index(string path, byte[] bytes, string digest, CancellationToken token)
    {
        using var stream = new MemoryStream(bytes);
        using var reader = new StreamReader(stream);
        var syntax = CSharpSyntaxTree.ParseText(reader.ReadToEnd(), cancellationToken: token)
            .GetCompilationUnitRoot(token);
        var labels = new List<string>();
        foreach (var type in syntax.DescendantNodes().OfType<TypeDeclarationSyntax>().Take(TYPES))
        {
            var methods = type.Members.OfType<MethodDeclarationSyntax>()
                .Select(m => m.Identifier.ValueText).Take(MEMBERS);
            var dependencies = type.DescendantNodes().OfType<ConstructorDeclarationSyntax>()
                .SelectMany(c => c.ParameterList.Parameters)
                .Concat(type.ParameterList?.Parameters ?? default)
                .Select(p => p.Type?.ToString()).Where(t => t != null).Distinct().Take(MEMBERS);
            var label = $"{path} · {type.Identifier.ValueText} ({string.Join(", ", methods)})" +
                $" → {string.Join(", ", dependencies)}";
            if (label.Length <= LINE)
                labels.Add(label);
        }
        return new FileSymbols { Path = path, Digest = digest, Labels = labels,
            Scoped = syntax.Members.OfType<FileScopedNamespaceDeclarationSyntax>().Any() };
    }

    internal static bool Safe(string root, string path)
    {
        if (path.Split('/').Any(s => s is ".." or "." or "" || s.Contains(':'))) return false;
        if (Path.IsPathRooted(path) || path.Contains('\\')) return false;
        foreach (var segment in path.Split('/'))
        {
            root = Path.Combine(root, segment);
            if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint)) return false;
        }
        return true;
    }

    private const int CacheCapacity = 1600;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, FileSymbols> _index = new();
    private const int MAX_FILES = 400;
    private const int MAX_BYTES = 192 * 1024;
    private const int TYPES = 16;
    private const int MEMBERS = 8;
    private const int LINE = 360;
    private const int MAX_CHARS = 4000;
}
