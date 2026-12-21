using System.IO;
using System.Text;

namespace Selkie.App.Hosting;

/// <summary>
/// Holds the exact bytes reviewed by a local editor and rejects stale or non-text writes.
/// </summary>
internal sealed class SourceDocument
{
    internal SourceDocument(string root, string file)
    {
        if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Editing through a linked checkout is disabled.");
        _root = root;
        FileName = file;
        using var stream = File.OpenRead(Resolve());
        _original = Read(stream);
        _bom = _original.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        Text = Strict.GetString(_original.AsSpan(_bom ? Encoding.UTF8.Preamble.Length : 0));
    }

    private string Resolve()
    {
        if (FileName.Split('/', '\\').Any(p => p.EndsWith('.') || p.EndsWith(' ')))
            throw new ArgumentException("Choose a regular file inside the checkout.");
        return CheckoutFiles.Resolve(_root, FileName);
    }

    private static byte[] Read(FileStream stream)
    {
        if (stream.Length > Limit) throw new IOException("Choose a UTF-8 file up to 1 MiB.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        if (bytes.Contains((byte)0)) throw new IOException("Binary files cannot be edited.");
        return bytes;
    }

    internal void Save(string text)
    {
        var path = Resolve();
        var encoding = new UTF8Encoding(_bom, true);
        if (text.Contains('\0') || encoding.GetByteCount(text) + encoding.Preamble.Length > Limit)
            throw new InvalidDataException("Save UTF-8 text up to 1 MiB.");
        var staging = Path.Combine(Path.GetDirectoryName(path)!, $".selkie-{Guid.NewGuid():N}.tmp");
        using var current = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (!Read(current).AsSpan().SequenceEqual(_original))
            throw new IOException("File changed on disk. Copy your edits before reloading the current version.");
        if (Text == text) return;
        byte[] replacement = [.. encoding.Preamble, .. encoding.GetBytes(text)];
        var created = false;
        try
        {
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                output.Write(replacement);
                output.Flush(true);
            }
            using var latest = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (!Read(latest).AsSpan().SequenceEqual(_original)) throw new IOException("File changed during save.");
            File.Replace(staging, path, null);
            _original = replacement;
            Text = text;
        }
        finally { if (created && File.Exists(staging)) File.Delete(staging); }
    }

    internal string FileName { get; }
    internal string Text { get; private set; }
    private const int Limit = 1024 * 1024;
    private static readonly UTF8Encoding Strict = new(false, true);
    private readonly string _root;
    private readonly bool _bom;
    private byte[] _original;
}
