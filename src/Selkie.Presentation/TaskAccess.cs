using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation;

/// <summary>
/// Describes a task's saved grant separately from restrictions on its next attempt.
/// </summary>
/// <param name="Item">
/// Card shown when the user selected the access action.
/// </param>
/// <param name="Policy">
/// Current limits for the owning project.
/// </param>
public sealed record TaskAccess(WorkItem Item, ExecutionPolicy Policy)
{
    public string? Restriction => Policy.FullAccessRestriction(Item.Workflow);
    public bool Granted => Item.FullAccess;
    public string Label => !Granted ? "Full access off" : Restriction == null ? "Full access" : "Grant restricted";
    public bool Active => Item.Stage == Stage.InProgress || Item.AwaitingInput;
    public bool CanChange => !Active && (Granted || Restriction == null);
    public bool ShowHint => Active || Restriction != null;
    public string ActionLabel => Granted ? "Revoke full access" : "Grant full access";
    public string Action => ActionLabel + "…";
    public string Hint => Active ? "Stop the task before changing access." :
        Restriction ?? (Granted ? "Applies to eligible roles on the next run and retries." :
            "This task uses the configured Codex permissions.");
    public string Confirmation => Granted
        ? $"{ActionLabel} for “{Item.Title}”?\n\nThe next run starts a new thread. The transcript stays here."
        : $"{ActionLabel} to “{Item.Title}”?\n\nEligible roles can run commands without approval, " +
          "use the network and change files outside this repository. This includes retries and follow-ups.";
}
