namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Named board column with ordered cards.
/// </summary>
/// <param name="Name">
/// Column heading.
/// </param>
/// <param name="Color">
/// Column accent brush.
/// </param>
/// <param name="Cards">
/// Tasks visible in this column.
/// </param>
public sealed record Lane(string Name, string Color, Card[] Cards);
