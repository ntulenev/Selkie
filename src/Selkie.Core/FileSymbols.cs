namespace Selkie.Core;

/// <summary>
/// Caches only bounded declaration signatures for a file content revision.
/// </summary>
internal sealed class FileSymbols
{
    internal required string Path { get; init; }
    internal required string Digest { get; init; }
    internal required List<string> Labels { get; init; }
    internal required bool Scoped { get; init; }
}
