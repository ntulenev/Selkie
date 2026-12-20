namespace Selkie.Presentation.ViewModels;

/// <summary>
/// A workspace-wide stage count.
/// </summary>
/// <param name="Label">
/// Display name.
/// </param>
/// <param name="Count">
/// Number of tasks.
/// </param>
/// <param name="Color">
/// Corresponding stage accent.
/// </param>
public sealed record DashboardCount(string Label, int Count, string Color);
