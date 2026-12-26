using System.Text;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Keeps event boundaries with each stream as text moves from partial output into the log.
/// </summary>
internal sealed class LogBuffer
{
    internal void Append(Entry entry)
    {
        if (entry.Text.Length == 0) return;
        _events.Add((entry.Id, Length));
        _text.Append(entry.Text);
    }

    internal void Commit(Entry entry, LogBuffer? output = null)
    {
        _events.Add((entry.Id, Length));
        if (entry.Source == "Follow-up" || entry.Source == "Board" && entry.Text == "Started")
            _text.AppendLine($"── Attempt {entry.Attempt} ──");
        _text.Append($"{entry.At:HH:mm:ss}  {entry.Source}   ");
        if (output is { Length: > 0 } && ConversationMessage.NeedsOutput(entry))
        {
            _text.Append(ConversationMessage.StatusLine(entry));
            Flush(output);
        }
        else _text.AppendLine(entry.Text);
    }

    internal void Flush(LogBuffer stream)
    {
        if (stream.Length == 0) return;
        stream.CopyEvents(_events, Length);
        _text.Append(stream._text).AppendLine();
        stream.Clear();
    }

    internal LogSnapshot Snapshot(WorkItemId? owner, IEnumerable<LogBuffer> streams)
    {
        var events = new List<(long, int)>(_events);
        StringBuilder? text = null;
        foreach (var stream in streams)
        {
            if (stream.Length == 0) continue;
            if (text == null) text = new StringBuilder().Append(_text);
            else if (text[^1] != '\n') text.AppendLine();
            stream.CopyEvents(events, text.Length);
            text.Append(stream._text);
        }
        return new LogSnapshot((text ?? _text).ToString(), owner, [.. events]);
    }

    internal void Clear()
    {
        _text.Clear();
        _events.Clear();
    }

    private void CopyEvents(List<(long, int)> events, int offset)
    {
        foreach (var (id, start) in _events) events.Add((id, start + offset));
    }

    private int Length => _text.Length;
    private readonly StringBuilder _text = new();
    private readonly List<(long Id, int Start)> _events = [];
}
