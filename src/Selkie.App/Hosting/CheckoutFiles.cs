using System.IO;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Bounds local file discovery to regular checkout entries and ignores build artifacts.
/// </summary>
internal static class CheckoutFiles
{
    internal static string Resolve(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains(':'))
            throw new ArgumentException("Use a relative checkout path.");
        var path = Path.GetFullPath(root);
        foreach (var part in relative.Split('/', '\\'))
        {
            if (part is "" or ".") continue;
            if (part.TrimEnd(' ', '.').Length == 0 || part.Equals(".git", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Invalid path component.");
            path = Path.Combine(path, part);
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Links are excluded.");
        }
        return path;
    }

    internal static IEnumerable<string> Files(string root)
    {
        var pending = new Queue<string>();
        pending.Enqueue(root);
        var remaining = ENTRY_LIMIT;
        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System, IgnoreInaccessible = true
        };
        while (pending.TryDequeue(out var directory))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory, "*", options))
            {
                if (--remaining < 0) yield break;
                if (_ignored.Contains(Path.GetFileName(path))) continue;
                if (Directory.Exists(path)) pending.Enqueue(path);
                else yield return Path.GetRelativePath(root, path);
            }
        }
    }

    internal static IEnumerable<LaunchProfile> Detect(string root)
    {
        foreach (var file in Files(root))
        {
            var name = Path.GetFileName(file);
            var folder = Path.GetDirectoryName(file);
            var profile = new LaunchProfile { Folder = string.IsNullOrEmpty(folder) ? "." : folder, Name = file };
            if (file.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                yield return profile with { Command = "dotnet run --project '" + name.Replace("'", "''") + "'" };
            else if (name == "package.json")
                yield return profile with { Command = "npm.cmd run dev" };
            else if (name == "index.html")
                yield return profile with { Command = "python -m http.server 8000 --bind 127.0.0.1",
                    Url = "http://127.0.0.1:8000/" };
            else if (name is "compose.yaml" or "compose.yml" or "docker-compose.yml" or "docker-compose.yaml")
                yield return profile with { Command = "docker compose up", StopCommand = "docker compose stop" };
        }
    }

    private const int ENTRY_LIMIT = 10000;
    private static readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase)
        { ".git", ".vs", ".idea", "node_modules", "obj", "bin", "artifacts", ".venv", ".selkie-worktrees" };
}
