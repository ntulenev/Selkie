using Selkie.Models.Workflows;

namespace Selkie.Models.Projects;

/// <summary>
/// Project-wide limits applied independently of the selected task template.
/// </summary>
public sealed record ExecutionPolicy
{
    /// <summary>
    /// Rejects invalid limits before a project can be used by the scheduler.
    /// </summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Standards);
        ArgumentNullException.ThrowIfNull(Knowledge);
        Knowledge.Validate();
        LastPlan?.Validate();
        if (PreviousRuns.IsDefault || PreviousRuns.Length > RunLimit) throw new ArgumentException("Invalid run log.");
        ArgumentNullException.ThrowIfNull(Languages);
        Languages.Validate();
        Starter?.Validate();
        Standards.Validate();
        DefaultWorkflow?.Validate();
        if (TargetBranch == null || TargetBranch.Length > MAX_BRANCH || TargetBranch.Any(char.IsWhiteSpace))
            throw new ArgumentException("Enter a branch name without spaces or leave it empty.");
        if (Memory == null || Memory.Length > MAX_MEMORY)
            throw new ArgumentException($"Limit project notes to {MAX_MEMORY} characters.");
        if (!Enum.IsDefined(Access)) throw new ArgumentException("Choose a valid project access limit.");
        if (CheckPreset is < 0 or > MAX_CHECK) throw new ArgumentException("Choose a verification preset.");
        if (TokenBudget is < 0 or > MAX_TOKENS)
            throw new ArgumentException("Choose a reported attempt budget from 0 to 10,000,000.");
        if (IdleLimit is < 0 or > MAX_IDLE_OPTION) throw new ArgumentException("Choose a valid idle limit.");
        if (Corrections is < 0 or > MAX_CORRECTIONS)
            throw new ArgumentException($"Allow at most {MAX_CORRECTIONS} automatic fixes.");
    }

    /// <summary>
    /// Explains which project or role limit prevents an explicit task grant.
    /// </summary>
    /// <param name="workflow">
    /// Workflow selected for the task, or null for a standard task.
    /// </param>
    public string? FullAccessRestriction(Workflow? workflow)
    {
        if (Access != ProfileAccess.Task)
            return "Project settings limit Codex access. Full access requires “Use task settings”.";
        if (RequireSandbox)
            return "This project requires a working sandbox. Full access is unavailable.";
        if (workflow == null) return null;
        var eligible = workflow.Graph is { } graph
            ? graph.Nodes.Any(node => node.Profile?.Access == ProfileAccess.Task)
            : workflow.Developer.Access == ProfileAccess.Task || workflow.Documentation?.Access == ProfileAccess.Task;
        return eligible ? null : "This workflow has no role that allows task access. Choose a different workflow.";
    }

    public System.Collections.Immutable.ImmutableArray<string> PreviousRuns { get; init; } = [];
    public Board.PlanRun? LastPlan { get; init; }
    public ProjectMemory Knowledge { get; init; } = new();
    public ProjectSetup? Starter { get; init; }
    public LanguagePlan Languages { get; init; } = new();
    public DevelopmentStandards Standards { get; init; } = new();
    public Workflow? DefaultWorkflow { get; init; }
    public ProfileAccess Access { get; init; } = ProfileAccess.Task;
    public int IdleLimit { get; init; }
    public bool RequireTests { get; init; }
    public bool DelegateReviews { get; init; }
    public bool RouteModels { get; init; }
    public bool IncludeSymbols { get; init; }
    public bool LearnCorrections { get; init; }
    public bool AllowNewSource { get; init; }
    public bool AutoMerge { get; init; }
    public bool CleanMerged { get; init; }
    public int TokenBudget { get; init; }
    public bool SaveCheckpoints { get; init; }
    public bool ExposeBoard { get; init; }
    public bool ListMcp { get; init; }
    public int CheckPreset { get; init; }
    public bool RequireSandbox { get; init; }
    public bool AutoCommit { get; init; }
    public bool FastForwardOnly { get; init; }
    public string TargetBranch { get; init; } = "";
    public string Memory { get; init; } = "";
    public bool IncludeMap { get; init; }
    public const int MAX_MEMORY = 4000;
    public int Corrections { get; init; }

    public const int RunLimit = 20;
    private const int MAX_CHECK = 4;
    private const int MAX_TOKENS = 10000000;
    private const int MAX_IDLE_OPTION = 3;
    private const int MAX_BRANCH = 200;
    private const int MAX_CORRECTIONS = 2;
}
