using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Accumulates only new events for the selected task and replaces partial text on completion.
/// </summary>
internal sealed class Transcript
{
    internal System.Collections.ObjectModel.ObservableCollection<ConversationMessage> Conversation { get; } = [];

    internal AttemptHistory Attempts { get; } = new();

    internal DateTime? LastActivity { get; private set; }
    internal string Activity { get; private set; } = "";

    internal LogSnapshot Read(HistoryPage page, WorkItemId? id)
    {
        var entries = page.Rows;
        if (_current != id || _first != entries.FirstOrDefault()?.Id || entries.LastOrDefault()?.Id < _cursor)
        {
            _current = id;
            _cursor = 0;
            Conversation.Clear();
            _live.Clear();
            Attempts.Clear();
            _first = entries.FirstOrDefault()?.Id;
            LastActivity = null;
            Activity = "";
            _committed.Clear();
            _attempt = null;
            _snapshot = new LogSnapshot("", id);
        }
        if (entries.Count == 0 || entries[^1].Id == _cursor) return _snapshot;
        foreach (var entry in entries)
        {
            if (entry.Id <= _cursor) continue;
            Attempts.Append(entry);
            if (entry.Context?.Kind == EventKind.Usage)
            {
                _cursor = entry.Id;
                continue;
            }
            if (_attempt != entry.Attempt || entry.Source == "Board")
            {
                foreach (var stream in _live.Values) _committed.Flush(stream.Log);
                _live.Clear();
                _attempt = entry.Attempt;
            }
            Append(entry);
            LastActivity = DateTime.SpecifyKind(entry.At, DateTimeKind.Utc);
            Activity = entry.Source switch
            {
                "Text" or "Agent" => "Writing response",
                "Command" or "Output" => "Running commands",
                "Files" => "Editing files",
                "You" => "Continuing",
                "Verification" => "Checking results",
                "Reviewer" => "Reviewing",
                "Workflow" => entry.Text.Split('\n')[0],
                _ => "Working"
            };
            _cursor = entry.Id;
        }
        _snapshot = _committed.Snapshot(id, _live.Values.Select(stream => stream.Log));
        return _snapshot;
    }

    private void Append(Entry entry)
    {
        // Legacy tool output has no completion event. Preserve its position before the next request or message.
        if (entry.Source != "Output" &&
            _live.Remove((entry.Attempt, null, null, null, true), out var legacy))
            _committed.Flush(legacy.Log);
        var tool = entry.Source is "Command" or "Output";
        if (!tool && entry.Source is not ("Text" or "Agent"))
        {
            if (entry.Source is "Request" or "You" or "Follow-up" or "Reviewer" or "Files" or "Verification" or "Workflow")
            {
                var item = new ConversationMessage(entry);
                item.Update(entry);
                Conversation.Add(item);
            }
            _committed.Commit(entry);
            return;
        }

        var context = entry.Context;
        var key = (entry.Attempt, context?.ThreadId, context?.TurnId, context?.ItemId, tool);
        if (!_live.TryGetValue(key, out var stream))
        {
            stream = (new ConversationMessage(entry), new LogBuffer());
            Conversation.Add(stream.Message);
        }
        stream.Message.Update(entry);
        var complete = entry.Source == "Agent" || context?.Kind == EventKind.CommandEnd;
        if (entry.Source is "Text" or "Output") stream.Log.Append(entry);
        else _committed.Commit(entry, complete && tool ? stream.Log : null);
        if (complete)
            _live.Remove(key);
        else _live[key] = stream;
    }

    private readonly Dictionary<(int Attempt, string? Thread, string? Turn, string? Item, bool Tool),
        (ConversationMessage Message, LogBuffer Log)> _live = [];
    private int? _attempt;
    private long? _first;
    private readonly LogBuffer _committed = new();
    private WorkItemId? _current;
    private long _cursor;
    private LogSnapshot _snapshot = new("");
}
