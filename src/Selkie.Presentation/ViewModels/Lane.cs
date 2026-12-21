using System.Collections.ObjectModel;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Named board column with ordered cards.
/// </summary>
/// <param name="name">
/// Column heading.
/// </param>
/// <param name="color">
/// Column accent brush.
/// </param>
/// <param name="cards">
/// Tasks visible in this column.
/// </param>
public sealed class Lane(string name, string color, Card[] cards)
{
    internal void Update(Card[] next)
    {
        var retained = next.ToHashSet();
        for (var index = Cards.Count - 1; index >= 0; index--)
            if (!retained.Contains(Cards[index])) Cards.RemoveAt(index);
        var existingCards = Cards.ToHashSet();
        for (var index = 0; index < next.Length; index++)
        {
            if (index < Cards.Count && Cards[index] == next[index]) continue;
            if (existingCards.Contains(next[index])) Cards.Move(Cards.IndexOf(next[index]), index);
            else Cards.Insert(index, next[index]);
        }
    }

    public string Name { get; } = name;
    public string Color { get; } = color;
    public ObservableCollection<Card> Cards { get; } = new(cards);
}
