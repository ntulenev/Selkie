namespace Selkie.Presentation.ViewModels;

/// <summary>
/// One color-coded line in a read-only unified patch.
/// </summary>
/// <param name="Text">
/// Git patch line.
/// </param>
public sealed record PatchLine(string Text)
{
    public string Kind => Text.Length == 0 ? "" : Text[..1];
}
