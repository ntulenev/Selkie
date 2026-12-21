using System.IO;
using Selkie.Models.Projects;
using Selkie.Persistence;

namespace Selkie.App.Hosting;

/// <summary>
/// Previews ignored .NET outputs and checks their contents again before a user-requested cleanup.
/// </summary>
internal sealed record OutputReview
{
    internal static async Task<List<OutputReview>> Discover(string root, CancellationToken token)
    {
        var outputs = new List<OutputReview>();
        var projects = CheckoutFiles.Files(root, token).Where(f => Path.GetExtension(f) is ".csproj" or ".fsproj" or ".vbproj");
        foreach (var parent in projects.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var folder in new[] { "bin", "obj" })
            {
                var relative = Path.Combine(parent ?? "", folder);
                if (!Directory.Exists(Path.Combine(root, relative))) continue;
                if (await Inspect(root, relative, token) is { } review) outputs.Add(review);
            }
        }
        return outputs;
    }

    internal static async Task<OutputReview?> Inspect(string root, string relative, CancellationToken token)
    {
        if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint)) return null;
        var full = CheckoutFiles.Resolve(root, relative);
        if (!await GitWorkspace.IgnoredOutputAsync(new RepositoryPath(root), relative, token)) return null;
        var pending = new Stack<string>();
        pending.Push(full);
        var files = new List<string>();
        long size = 0;
        while (pending.TryPop(out var folder))
        {
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if (files.Count >= EntryLimit || entry.Name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                    entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
                if (entry is DirectoryInfo directory) pending.Push(directory.FullName);
                var length = (entry as FileInfo)?.Length ?? 0;
                size += length;
                files.Add($"{entry.FullName}|{length}|{entry.LastWriteTimeUtc.Ticks}");
            }
        }
        files.Sort(StringComparer.Ordinal);
        return new OutputReview { Relative = relative, Bytes = size, Entries = files };
    }

    internal async Task Recycle(string root, CancellationToken token)
    {
        var actual = await Inspect(root, Relative, token);
        if (actual == null || !actual.Entries.SequenceEqual(Entries))
            throw new InvalidOperationException("The selected directory changed. Scan again before cleaning.");
        token.ThrowIfCancellationRequested();
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(CheckoutFiles.Resolve(root, Relative),
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    internal string Relative { get; private init; } = "";
    internal long Bytes { get; private init; }
    private List<string> Entries { get; init; } = [];
    private const int EntryLimit = 50000;
}
