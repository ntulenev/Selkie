using System.Text.RegularExpressions;

namespace Selkie.Models.Projects;

/// <summary>
/// Generates stable, unique Git branch names from a project template and the initial task title.
/// </summary>
public static class BranchTemplate
{
    /// <summary>
    /// Expands the supported placeholders and rejects ambiguous or invalid ref names.
    /// </summary>
    /// <param name="template">
    /// Project template containing the mandatory task identifier.
    /// </param>
    /// <param name="id">
    /// Persistent task identifier.
    /// </param>
    /// <param name="title">
    /// Task title at first launch.
    /// </param>
    public static string Expand(string template, Guid id, string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(template);
        ArgumentNullException.ThrowIfNull(title);
        if (!template.Contains(ID, StringComparison.Ordinal))
            throw new ArgumentException("Include {task-id} in the branch template.");
        var slug = Regex.Replace(title.ToLowerInvariant(), @"[^\p{L}\p{Nd}]+", "-").Trim('-');
        if (slug.Length > SLUG_LIMIT) slug = slug[..SLUG_LIMIT].TrimEnd('-');
        var branch = template.Replace(ID, id.ToString("N")).Replace(TITLE, slug.Length == 0 ? "task" : slug);
        if (branch.StartsWith('-') || System.Text.Encoding.UTF8.GetByteCount(template) > MAX_TEMPLATE
            || template.IndexOf(ID, StringComparison.Ordinal) != template.LastIndexOf(ID, StringComparison.Ordinal)
            || template.IndexOf(TITLE, StringComparison.Ordinal) !=
                template.LastIndexOf(TITLE, StringComparison.Ordinal)
            || branch.Contains("..", StringComparison.Ordinal)
            || branch.Split('/').Any(s => s.Length == 0 || s.StartsWith('.') || s.EndsWith('.')
                || s.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)
                || s.Any(c => !char.IsLetterOrDigit(c) && c is not ('-' or '_' or '.'))))
            throw new ArgumentException("Invalid Git branch template. Try feature/{task-id}-{title}.");
        return branch;
    }

    public const string Default = "feature/selkie-{task-id}";
    private const string ID = "{task-id}";
    private const int SLUG_LIMIT = 48;
    private const int MAX_TEMPLATE = 60;
    private const string TITLE = "{title}";
}
