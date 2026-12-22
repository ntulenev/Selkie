namespace Selkie.App.Views;

/// <summary>
/// Orders local matches by specificity, preserving recent activity within each group.
/// </summary>
internal enum MatchQuality
{
    Exact,
    Prefix,
    Substring,
    Initials,
    Subsequence,
    None
}
