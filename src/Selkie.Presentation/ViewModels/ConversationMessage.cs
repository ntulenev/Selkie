using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// A single live response or tool invocation and the final text that supersedes its stream.
/// </summary>
public sealed partial class ConversationMessage : ObservableObject
{
    internal ConversationMessage(Entry entry)
    {
        At = entry.At;
        Source = entry.Source switch { "Text" => "Agent", "Output" => "Command", _ => entry.Source };
        Heading = Tool ? entry.Text.Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault() ?? Source : Source;
    }

    internal void Update(Entry entry)
    {
        if (entry.Context?.Kind == EventKind.CommandStart) return;
        if (entry.Source is "Text" or "Output") Text += entry.Text;
        else if (Text.Length > 0 && NeedsOutput(entry))
            Text = StatusLine(entry) + Text;
        else Text = entry.Text;
    }

    // The first newline separates the status from the aggregate. Later newlines belong to the payload.
    internal static bool NeedsOutput(Entry entry)
    {
        var separator = entry.Text.IndexOf('\n');
        return entry.Context?.Kind == EventKind.CommandEnd && (separator < 0 || separator == entry.Text.Length - 1);
    }

    internal static string StatusLine(Entry entry) => entry.Text.EndsWith('\n') ? entry.Text : entry.Text + "\n";

    public DateTime At { get; }
    public string Source { get; }
    public string Heading { get; }
    public bool Tool => Source is "Command" or "Files" or "Verification";
    public string Markdown => Tool ? "" : Text;
    [NotifyPropertyChangedFor(nameof(Markdown))]
    [ObservableProperty] public partial string Text { get; set; } = "";
    public bool Message => !Tool;
}
