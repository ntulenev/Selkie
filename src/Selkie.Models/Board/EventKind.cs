namespace Selkie.Models.Board;

/// <summary>
/// Structured event lifecycle for replay independently of the display label.
/// </summary>
public enum EventKind
{
    MessageDelta, Message, CommandStart, CommandOutput, CommandEnd, FileChange, Usage, Workflow, AutomaticDelivery
}
