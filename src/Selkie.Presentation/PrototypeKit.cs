namespace Selkie.Presentation;

/// <summary>
/// A reusable starter file, run command and editable architecture guidance.
/// </summary>
public sealed record PrototypeKit
{
    public string Label { get; init; } = "";
    public string FileName { get; init; } = "";
    public string Content { get; init; } = "";
    public string Command { get; init; } = "";
    public string Architecture { get; init; } = "";
    public string Stack { get; init; } = "";
    public string Conventions { get; init; } = "";
}
