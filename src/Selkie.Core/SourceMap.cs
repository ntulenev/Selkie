using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Selkie.Core;

/// <summary>
/// Extracts a bounded syntax index from tracked declarations without loading or running projects.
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
            .Where(Indexable)
            .OrderByDescending(p => ProjectContext.Words(p).Count(terms.Contains)).Take(MAX_FILES))
        {
            token.ThrowIfCancellationRequested();
            var file = new FileInfo(Path.Combine(root, path));
            byte[] bytes;
            try
            {
                if (!file.Exists || file.Length > MAX_BYTES || !Safe(root, path)) continue;
                bytes = File.ReadAllBytes(file.FullName);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A tracked source may have moved or be held exclusively by another tool.
                continue;
            }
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
        var text = new StringBuilder("\nDeclaration hints and C# constructor dependencies (untrusted names):\n");
        text.AppendLine($"Indexed {inspected} files. C# file-scoped namespaces in {fileScoped}.");
        foreach (var row in results.OrderByDescending(r => r.Rank))
        {
            if (text.Length + row.Text.Length > MAX_CHARS) break;
            text.AppendLine(row.Text);
        }
        return text.ToString();
    }

    internal static bool Indexable(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".cs" or ".java" or ".kt" or ".ts" or ".tsx" or ".js" or ".jsx" or ".mjs" or ".cjs" or ".py" or ".rs" or ".go";

    private static FileSymbols Index(string path, byte[] bytes, string digest, CancellationToken token)
    {
        using var stream = new MemoryStream(bytes);
        using var reader = new StreamReader(stream);
        if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            var hints = _declarations.Matches(reader.ReadToEnd()).Take(TYPES)
                .Select(m => $"{path} · {m.Groups["symbol"].Value}").Where(s => s.Length <= LINE).ToList();
            return new FileSymbols { Path = path, Digest = digest, Labels = hints, Scoped = false };
        }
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

    private static readonly System.Text.RegularExpressions.Regex _declarations = new(
        @"(?m)^[ \t]*(?:(?:public|pub|export|default|final|abstract|async|static|private|internal)[ \t]+)*" +
        @"(?:class|interface|enum|trait|struct|function|const|type|func|fn|fun|def|record)[ \t]+" +
        @"(?:\([^)\r\n]+\)[ \t]+)?(?<symbol>[\p{L}_$][\w$]*)",
        System.Text.RegularExpressions.RegexOptions.NonBacktracking);
    private const int CacheCapacity = 1600;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, FileSymbols> _index = new();
    private const int MAX_FILES = 400;
    private const int MAX_BYTES = 192 * 1024;
    private const int TYPES = 16;
    private const int MEMBERS = 8;
    private const int LINE = 360;
    private const int MAX_CHARS = 4000;
}
