using Selkie.App.Hosting;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Selkie.App.Views;

/// <summary>
/// Stages a reviewed output manifest, Markdown release notes and SHA-256 digest in a new directory.
/// </summary>
internal static class LocalDelivery
{
    internal static string[] Manifest(string root, string source)
    {
        if (string.IsNullOrWhiteSpace(source) || source.Trim() == ".")
            throw new ArgumentException("Choose a dedicated output subfolder.");
        var path = CheckoutFiles.Resolve(root, source);
        if (Path.TrimEndingDirectorySeparator(path) == Path.TrimEndingDirectorySeparator(root))
            throw new ArgumentException("Choose a dedicated output subfolder.");
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false
        };
        var files = new List<string>();
        foreach (var file in Directory.EnumerateFiles(path, "*", options))
        {
            var name = Path.GetRelativePath(path, file);
            if (name.Split(Path.DirectorySeparatorChar).Any(p => p.StartsWith('.')) ||
                _restricted.Contains(Path.GetExtension(name)))
                throw new IOException($"Remove hidden or sensitive files from the output first: {name}");
            files.Add(name);
            if (files.Count > MAX_FILES) throw new IOException("More than 10,000 files in the selected output.");
        }
        if (files.Count == 0) throw new IOException("No files to package.");
        return files.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static string Package(string root, string source, string destination, string version, string notes,
        string[] reviewed, CancellationToken token)
    {
        if (!Regex.IsMatch(version, @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z"))
            throw new ArgumentException("Use a stable version such as 1.0.0.");
        if (string.IsNullOrWhiteSpace(notes)) throw new ArgumentException("Add release notes.");
        if (!reviewed.SequenceEqual(Manifest(root, source))) throw new IOException("Output changed. Scan again.");
        var target = Path.Combine(destination, "v" + version);
        var temp = Path.Combine(destination, ".selkie-" + Guid.NewGuid().ToString("N"));
        var archive = $"prototype-{version}.zip";
        var zip = Path.Combine(temp, archive);
        var doc = Path.Combine(temp, "README.md");
        var hashes = Path.Combine(temp, "SHA256SUMS.txt");
        var folder = CheckoutFiles.Resolve(root, source);
        if (Path.GetRelativePath(folder, destination).Split(Path.DirectorySeparatorChar)[0] != ".." &&
            !Path.IsPathRooted(Path.GetRelativePath(folder, destination)))
            throw new IOException("Choose a destination outside the packaged folder.");
        Directory.CreateDirectory(temp);
        try
        {
            using (var stream = new FileStream(zip, FileMode.CreateNew, FileAccess.Write))
            using (var pack = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var name in reviewed)
                {
                    token.ThrowIfCancellationRequested();
                    pack.CreateEntryFromFile(CheckoutFiles.Resolve(folder, name), name.Replace('\\', '/'));
                }
            }
            File.WriteAllText(doc, $"# Release {version}\n\n{notes.Trim()}\n");
            File.WriteAllText(hashes, Digest(zip) + Digest(doc));
            token.ThrowIfCancellationRequested();
            Directory.Move(temp, target);
            return target;
        }
        catch
        {
            File.Delete(zip);
            File.Delete(doc);
            File.Delete(hashes);
            Directory.Delete(temp);
            throw;
        }
    }

    private static string Digest(string path)
    {
        using var stream = File.OpenRead(path);
        return $"{Convert.ToHexString(SHA256.HashData(stream))}  {Path.GetFileName(path)}\n";
    }

    private const int MAX_FILES = 10000;
    private static readonly HashSet<string> _restricted = new(StringComparer.OrdinalIgnoreCase)
        { ".pfx", ".p12", ".pem", ".key", ".sqlite", ".db", ".env" };
}
