namespace Selkie.Models.Board;

/// <summary>
/// Describes the rule preventing the next automatic start.
/// </summary>
public enum QueueHold
{
    None, Paused, Review, PlanAttention, PriorStep, WorkerLimit
}
