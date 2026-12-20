using System.Text;
using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Accumulates only new events for the selected task and replaces partial text on completion.
/// </summary>
internal sealed class Transcript
{
    internal System.Collections.ObjectModel.ObservableCollection<ConversationMessage> Conversation { get; } = [];

    internal AttemptHistory Attempts { get; } = new();
    internal bool Loading { get; private set; }

    internal DateTime? LastActivity { get; private set; }
    internal string Activity { get; private set; } = "";

    internal string Read(IBoard board, WorkItemId? id)
    {
        if (_current != id)
        {
            _current = id;
            _cursor = 0;
            Conversation.Clear();
            _live.Clear();
            Attempts.Clear();
            Loading = false;
            LastActivity = null;
            Activity = "";
            _committed.Clear();
            _message.Clear();
            _output.Clear();
            _snapshot = "";
        }
        if (id == null) return "";
        var entries = board.History(id, _cursor, PAGE_SIZE);
        Loading = entries.Count == PAGE_SIZE;
        if (entries.Count == 0) return _snapshot;
        foreach (var entry in entries)
        {
            Attempts.Append(entry);
            if (entry.Context?.Kind == EventKind.Usage)
            {
                _cursor = entry.Id;
                continue;
            }
            UpdateConversation(entry);
            if (entry.Source == "Follow-up") _committed.AppendLine($"── Attempt {entry.Attempt} ──");
            switch (entry.Source)
            {
                case "Text": _message.Append(entry.Text); break;
                case "Output": _output.Append(entry.Text); break;
                default:
                    if (entry.Source == "Agent") _message.Clear();
                    if (entry.Source == "Command") _output.Clear();
                    if (entry.Source != "Command" && _output.Length > 0)
                    {
                        _committed.AppendLine(_output.ToString());
                        _output.Clear();
                    }
                    if (entry.Source == "Board")
                    {
                        if (_message.Length > 0) _committed.AppendLine(_message.ToString());
                        _message.Clear();
                        _output.Clear();
                        if (entry.Text == "Started") _committed.AppendLine($"── Attempt {entry.Attempt} ──");
                    }
                    _committed.AppendLine($"{entry.At:HH:mm:ss}  {entry.Source}   {entry.Text}");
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
        _snapshot = string.Concat(_committed, _message, _output);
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
    private const int PAGE_SIZE = 256;
    private readonly StringBuilder _committed = new();
    private readonly StringBuilder _message = new();
    private readonly StringBuilder _output = new();
    private WorkItemId? _current;
    private long _cursor;
    private string _snapshot = "";
}
