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
        else if (entry.Context?.Kind == EventKind.CommandEnd && entry.Text.EndsWith('\n'))
            Text = entry.Text + Text;
        else Text = entry.Text;
    }

    public DateTime At { get; }
    public string Source { get; }
    public string Heading { get; }
    public bool Tool => Source is "Command" or "Files" or "Verification";
    public string Markdown => Tool ? "" : Text;
    [NotifyPropertyChangedFor(nameof(Markdown))]
    [ObservableProperty] public partial string Text { get; set; } = "";
    public bool Message => !Tool;
}
