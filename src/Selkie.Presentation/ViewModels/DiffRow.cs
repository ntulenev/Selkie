using System.Text.RegularExpressions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Aligned line pair with original coordinates for local review comments.
/// </summary>
/// <param name="Left">
/// Original line number, absent for insertions.
/// </param>
/// <param name="Before">
/// Text before the change.
/// </param>
/// <param name="Right">
/// New line number, absent for deletions.
/// </param>
/// <param name="After">
/// Text after the change.
/// </param>
/// <param name="Changed">
/// Indicates an insertion, replacement or deletion.
/// </param>
public sealed record DiffRow(int? Left, string Before, int? Right, string After, bool Changed)
{
    /// <summary>
    /// Aligns contiguous replacement runs inside unified Git hunks.
    /// </summary>
    /// <param name="patch">
    /// One file's unified patch.
    /// </param>
    public static IReadOnlyList<DiffRow> Parse(string patch)
    {
        var rows = new List<DiffRow>();
        var removed = new Queue<string>();
        var added = new Queue<string>();
        var left = 0;
        var right = 0;
        var inHunk = false;
        foreach (var line in patch.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                Flush();
                var header = _hunk.Match(line);
                if (!header.Success) throw new InvalidDataException("Invalid Git hunk header.");
                left = int.Parse(header.Groups["left"].Value);
                right = int.Parse(header.Groups["right"].Value);
                inHunk = true;
                rows.Add(new(null, line, null, "", false));
                continue;
            }
            if (!inHunk || line.Length == 0) continue;
            switch (line[0])
            {
                case '-': removed.Enqueue(line[1..]); break;
                case '+': added.Enqueue(line[1..]); break;
                case ' ':
                    Flush();
                    rows.Add(new(left++, line[1..], right++, line[1..], false));
                    break;
            }
        }
        Flush();
        if (rows.Count == 0)
            rows.Add(new(null, patch.Contains("GIT binary patch", StringComparison.Ordinal)
                ? "Binary file" : "No text changes", null, "", false));
        return rows;

        void Flush()
        {
            while (removed.Count != 0 || added.Count != 0)
                rows.Add(new(removed.Count == 0 ? null : left++, removed.TryDequeue(out var old) ? old : "",
                    added.Count == 0 ? null : right++, added.TryDequeue(out var next) ? next : "", true));
        }
    }

    private static readonly Regex _hunk = new(@"^@@ -(?<left>\d+)(?:,\d+)? \+(?<right>\d+)(?:,\d+)? @@");
}
