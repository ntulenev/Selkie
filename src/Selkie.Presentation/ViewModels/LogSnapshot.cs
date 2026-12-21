using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Maps character offsets in a rendered log back to the events retained on a newer page.
/// </summary>
public sealed class LogSnapshot
{
    internal LogSnapshot(string text, WorkItemId? owner = null, (long Id, int Start)[]? events = null)
    {
        Text = text;
        _owner = owner;
        _events = events ?? [];
    }

    /// <summary>
    /// Finds a character by event identity and position within the event, even for identical lines.
    /// </summary>
    /// <param name="previous">
    /// Snapshot containing the character before the page changed.
    /// </param>
    /// <param name="position">
    /// Character offset in the previous snapshot.
    /// </param>
    public int Translate(LogSnapshot previous, int position)
    {
        if (_owner != previous._owner || position < 0 || position >= previous.Text.Length) return -1;
        for (var index = previous._events.Length - 1; index >= 0; index--)
        {
            var (id, start) = previous._events[index];
            if (start > position) continue;
            for (var next = 0; next < _events.Length; next++)
            {
                if (_events[next].Id != id) continue;
                var offset = _events[next].Start + (position - start);
                var end = next + 1 < _events.Length ? _events[next + 1].Start : Text.Length;
                return offset < end ? offset : -1;
            }
            break;
        }
        return -1;
    }

    public string Text { get; }
    public (WorkItemId? Owner, long Id)? FirstEvent => _events.Length == 0 ? null : (_owner, _events[0].Id);

    private readonly WorkItemId? _owner;
    private readonly (long Id, int Start)[] _events;
}
