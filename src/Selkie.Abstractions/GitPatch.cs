namespace Selkie.Abstractions;

/// <summary>
/// A bounded unified patch and an explicit indication when more text exists.
/// </summary>
public sealed record GitPatch
{
    public required string Text { get; init; }
    public required bool Truncated { get; init; }
}
