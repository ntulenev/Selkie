namespace Selkie.Models.Board;

/// <summary>
/// Distinguishes explicit permission decisions from arbitrary typed text.
/// </summary>
public sealed record HumanReply
{
    private HumanReply(string text, bool? decision)
    {
        Text = text;
        Approved = decision;
    }

    /// <summary>
    /// Answers a free-form question without granting permissions.
    /// </summary>
    /// <param name="text">
    /// Nonempty user response.
    /// </param>
    public static HumanReply Answer(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return new HumanReply(text, null);
    }

    /// <summary>
    /// Records an explicit approval or refusal.
    /// </summary>
    /// <param name="approved">
    /// Whether the displayed request was granted.
    /// </param>
    public static HumanReply Decide(bool approved) => new(approved ? "Approve" : "Decline", approved);

    public string Text { get; }
    public bool? Approved { get; }
    public Block Kind => Approved.HasValue ? Block.Approval : Block.Question;
}
