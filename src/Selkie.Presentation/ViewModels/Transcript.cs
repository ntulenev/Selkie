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
            _message.Clear();
            _output.Clear();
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
            UpdateConversation(entry);
            switch (entry.Source)
            {
                case "Text": _message.Append(entry); break;
                case "Output": _output.Append(entry); break;
                default:
                    if (entry.Source == "Agent") _message.Clear();
                    if (entry.Source != "Command") _committed.Flush(_output);
                    if (entry.Source == "Board") _committed.Flush(_message);
                    _committed.Commit(entry, _output);
                    if (entry.Source == "Command") _output.Clear();
                    break;
            }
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
        _snapshot = _committed.Snapshot(id, _message, _output);
        return _snapshot;
    }

    private void UpdateConversation(Entry entry)
    {
        if (entry.Source is not ("Text" or "Agent" or "Request" or "You" or "Follow-up" or "Reviewer"
            or "Command" or "Output" or "Files" or "Verification" or "Workflow")) return;
        var tool = entry.Source is "Command" or "Output";
        var key = (entry.Attempt, entry.Context?.ItemId, tool);
        var streamed = tool || entry.Source is "Text" or "Agent";
        if (!streamed || !_live.TryGetValue(key, out var item) || entry.Source == "Command" && entry.Context == null)
        {
            item = new ConversationMessage(entry);
            Conversation.Add(item);
        }
        item.Update(entry);
        if (!streamed) return;
        if (entry.Source == "Agent" || entry.Context?.Kind == EventKind.CommandEnd)
            _live.Remove(key);
        else _live[key] = item;
    }

    private readonly Dictionary<(int Attempt, string? Item, bool Tool), ConversationMessage> _live = [];
    private long? _first;
    private readonly LogBuffer _committed = new();
    private readonly LogBuffer _message = new();
    private readonly LogBuffer _output = new();
    private WorkItemId? _current;
    private long _cursor;
    private LogSnapshot _snapshot = new("");
}
