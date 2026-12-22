namespace Selkie.Models.Board;

/// <summary>
/// Bounds task titles and excerpts without splitting UTF-16 surrogate pairs.
/// </summary>
public static class TextPreview
{
    /// <summary>
    /// Returns the longest complete prefix within the requested storage limit.
    /// </summary>
    /// <param name="text">
    /// Original text.
    /// </param>
    /// <param name="limit">
    /// Maximum number of UTF-16 code units.
    /// </param>
    public static string Prefix(string text, int limit)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        if (text.Length <= limit) return text;
        if (limit > 0 && char.IsHighSurrogate(text[limit - 1])) limit--;
        return text[..limit];
    }
}
