namespace Selkie.Presentation;

/// <summary>
/// Preserves pane dimensions and visibility for a local working mode.
/// </summary>
public sealed record PaneLayout
{
    public double Sidebar { get; init; }
    public double Height { get; init; }
    public double Split { get; init; }
    public bool Hidden { get; init; }
    public bool Pinned { get; init; }
}
