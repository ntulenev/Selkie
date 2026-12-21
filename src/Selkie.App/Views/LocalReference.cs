using System.IO;
using System.Text.RegularExpressions;

namespace Selkie.App.Views;

/// <summary>
/// Resolves only existing local text previews inside the task checkout, without shell execution.
/// </summary>
internal static class LocalReference
{
    internal static (string Path, string Content) Read(string checkout, string reference, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var file = Resolve(checkout, reference);
        using var input = File.OpenRead(file);
        if (input.Length > MAX_PREVIEW) throw new IOException(INVALID);
        token.ThrowIfCancellationRequested();
        using var reader = new StreamReader(input);
        return (file, reader.ReadToEnd());
    }

    internal static string Resolve(string checkout, string reference)
    {
        var path = Uri.UnescapeDataString(reference.Split('#')[0]);
        path = Regex.Replace(path, @":\d+(:\d+)?$", "");
        if (path is ['/', _, ':', ..]) path = path[1..];
        var file = ResolveFile(checkout, path);
        if (new FileInfo(file).Length > MAX_PREVIEW) throw new IOException(INVALID);
        return file;
    }

    internal static string ResolveFile(string checkout, string path)
    {
        if (path.Replace('/', '\\').StartsWith(@"\\", StringComparison.Ordinal) ||
            checkout.StartsWith(@"\\", StringComparison.Ordinal)) throw new IOException(INVALID);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(checkout));
        var file = Path.GetFullPath(path, root);
        var relative = Path.GetRelativePath(root, file);
        if (Path.IsPathRooted(relative) || relative.Contains(':') ||
            relative.Split(Path.DirectorySeparatorChar).Any(p => p is ".." || p.EndsWith(' ') || p.EndsWith('.') ||
                p.Equals(".git", StringComparison.OrdinalIgnoreCase)))
            throw new IOException(INVALID);
        for (string? part = file; part != null; part = Path.GetDirectoryName(part))
            if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) throw new IOException(INVALID);
        if (!File.Exists(file)) throw new IOException("This file is no longer in the checkout.");
        return file;
    }

    private const int MAX_PREVIEW = 1024 * 1024;
    private const string INVALID = "Choose a regular file up to 1 MiB inside this task's checkout.";
}
