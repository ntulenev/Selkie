using Selkie.Abstractions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// One graph row with a fixed lane for its node and paths to the following row.
/// </summary>
public sealed class CommitRow
{
    /// <summary>
    /// Finds a commit by hash, subject, author or decorated reference without removing intervening graph nodes.
    /// </summary>
    /// <param name="text">
    /// Literal search term.
    /// </param>
    public bool Matches(string text) => Commit.Subject.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        Commit.Author.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        Commit.Id.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        Commit.References.Contains(text, StringComparison.OrdinalIgnoreCase);

    public required GitCommit Commit { get; init; }
    public required int Lane { get; init; }
    public required int[] Through { get; init; }
    public required int[] Outgoing { get; init; }
    public required bool Incoming { get; init; }
    public string ShortId => Commit.Id[..ABBREVIATION];
    public string Date => Commit.Authored.ToLocalTime().ToString("dd MMM yyyy");
    public string Details => $"{Commit.Author}   ·   {Commit.Authored.ToLocalTime():dd MMM yyyy, HH:mm zzz}";
    public bool Merge => Commit.Parents.Length > 1;
    public string Comparison => Merge ? $"First parent {Commit.Parents.First()[..ABBREVIATION]}" :
        Commit.Parents.Length == 0 ? "Initial commit" : $"Parent {Commit.Parents.First()[..ABBREVIATION]}";

    private const int ABBREVIATION = 8;
}
