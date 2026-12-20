namespace Selkie.App.Views;

/// <summary>
/// Pairs a searchable board action with its keyboard hint or project name.
/// </summary>
/// <param name="Label">
/// Display name of the action or destination.
/// </param>
/// <param name="Hint">
/// Shortcut or project shown at the end of the row.
/// </param>
/// <param name="Invoke">
/// Action to perform after dismissing the palette.
/// </param>
internal sealed record PaletteEntry(string Label, string Hint, Action Invoke);
