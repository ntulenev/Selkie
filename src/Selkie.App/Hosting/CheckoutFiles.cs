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

    internal static IEnumerable<string> Files(string root, CancellationToken token = default)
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
                token.ThrowIfCancellationRequested();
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
            {
                var command = "dotnet run --project '" + name.Replace("'", "''") + "'";
                yield return profile with { Command = command };
                foreach (var item in LaunchSettings(root, profile, command)) yield return item;
            }
            else if (file.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
                yield return profile with { Command = "dotnet build '" + name.Replace("'", "''") + "'" };
            else if (name == "package.json")
                yield return profile with { Command = "npm.cmd run dev" };
            else if (name == "index.html")
                yield return profile with { Command = "python -m http.server 8000 --bind 127.0.0.1",
                    Url = "http://127.0.0.1:8000/" };
            else if (name is "compose.yaml" or "compose.yml" or "docker-compose.yml" or "docker-compose.yaml")
                yield return profile with { Command = "docker compose up", StopCommand = "docker compose stop" };
        }
    }

    private static List<LaunchProfile> LaunchSettings(string root, LaunchProfile profile, string command)
    {
        const int maxSettings = 256 * 1024;
        var found = new List<LaunchProfile>();
        try
        {
            var path = Resolve(root, Path.Combine(profile.Folder, "Properties", "launchSettings.json"));
            if (new FileInfo(path).Length > maxSettings) return found;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("profiles", out var profiles)) return found;
            foreach (var pair in profiles.EnumerateObject())
            {
                if (!pair.Value.TryGetProperty("commandName", out var kind) || kind.GetString() != "Project") continue;
                var url = pair.Value.TryGetProperty("applicationUrl", out var value)
                    ? value.GetString()?.Split(';').FirstOrDefault(LoopbackEndpoint.Accepts) : null;
                found.Add(profile with { Name = $"{profile.Name} · {pair.Name}", Url = url ?? "",
                    Command = command + " --launch-profile '" + pair.Name.Replace("'", "''") + "'" });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidOperationException or System.Text.Json.JsonException) { return found; }
        return found;
    }

    private const int ENTRY_LIMIT = 10000;
    private static readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase)
        { ".git", ".vs", ".idea", "node_modules", "target", "dist", "build", ".gradle", "__pycache__", "obj", "bin", "artifacts", ".venv", ".selkie-worktrees" };
}
