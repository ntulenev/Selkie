namespace Selkie.Models.Board;

/// <summary>
/// Extracts a short local account of an accepted result without using logs or another agent turn.
/// </summary>
public static class TaskSummary
{
    /// <summary>
    /// Selects concise outcome lines, excluding fenced code, headings and empty lines.
    /// </summary>
    /// <param name="item">
    /// Accepted task with the original final agent response.
    /// </param>
    public static string Automatic(WorkItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Stage != Stage.Done) throw new InvalidOperationException("Only accepted tasks have summaries.");
        using var reader = new StringReader(item.Result ?? "");
        var lines = new List<string>();
        var fenced = false;
        while (lines.Count < LINE_LIMIT && reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }
            if (fenced || line.StartsWith('#') || line.StartsWith('>')) continue;
            line = line.TrimStart('-', ' ', '*', '•').Replace("**", "").Trim();
            if (line.Length > 0) lines.Add(line);
        }
        var result = lines.Count == 0 ? item.Title : string.Join(" ", lines);
        if (result.Length <= MAX_LENGTH) return result;
        var end = MAX_LENGTH - 1;
        if (char.IsHighSurrogate(result[end - 1])) end--;
        return result[..end].TrimEnd() + "…";
    }

    public const int MAX_LENGTH = 480;
    private const int LINE_LIMIT = 3;
}
