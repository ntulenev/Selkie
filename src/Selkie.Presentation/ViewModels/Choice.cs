namespace Selkie.Presentation.ViewModels;

/// <summary>
/// One selectable option with a provider value and a human-readable label.
/// </summary>
/// <param name="Value">
/// Persisted value, empty when inheriting defaults.
/// </param>
/// <param name="Label">
/// Visible option text.
/// </param>
public sealed record Choice(string Value, string Label);
