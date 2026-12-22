using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Core;

/// <summary>
/// Maps one final agent and delivery outcome to the state and audit event to persist together.
/// </summary>
internal sealed record AttemptCompletion
{
    internal static AttemptCompletion Decide(WorkItem card, DeliveryOutcome delivery, string? result,
        Exception? error, bool cancelled, bool budgetReached, bool idleExpired)
    {
        if (delivery.VerificationError is { } detail)
            return new(card.Complete(result!), "Post-merge verification stopped. Project paused. " +
                "Inspect the delivery log and merged revision before resuming. " + detail, "Delivery", true);
        if (delivery.Accepted)
        {
            var message = delivery.CleanupWarning is { } warning
                ? $"Merged and verified. Check worktree cleanup. {warning}" : "Merged and verified.";
            return new(card.Complete(result!).Accept(), message, "Delivery");
        }
        if (cancelled)
        {
            var reason = budgetReached ? "Reported token budget reached." :
                idleExpired ? "Project idle limit reached. Check the execution log before retrying." : "Execution stopped.";
            return new(card.Fail(Block.Interrupted, reason), reason);
        }
        if (error == null) return new(card.Complete(result!), "Ready for review");
        var text = string.IsNullOrWhiteSpace(error.Message) ? error.GetType().Name : error.Message;
        return new(card.Fail(error is TurnFailedException ? Block.Failure : Block.Technical, text), text);
    }

    private AttemptCompletion(WorkItem card, string message, string source = "Board", bool pause = false)
    {
        Card = card;
        Message = message;
        Source = source;
        Pause = pause;
    }

    internal WorkItem Card { get; }
    internal string Message { get; }
    internal string Source { get; }
    internal bool Pause { get; }
}
