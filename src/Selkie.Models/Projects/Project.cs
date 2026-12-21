namespace Selkie.Models.Projects;

/// <summary>
/// Repository identity and validated execution defaults shared by its tasks.
/// </summary>
public sealed record Project
{
    /// <summary>
    /// Registers a local working directory.
    /// </summary>
    /// <param name="name">
    /// Name displayed in the sidebar.
    /// </param>
    /// <param name="path">
    /// Normalized checkout root.
    /// </param>
    public Project(string name, RepositoryPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Name = name;
        Path = path;
    }

    public ProjectId Id { get; private init; } = ProjectId.New();
    public string Name
    {
        get;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            field = value.Trim();
        }
    }

    public RepositoryPath Path { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); }
    public string Model { get; init; } = "";
    public string Effort { get; init; } = "";
    public string Instructions { get; init; } = "";
    public bool VerifyBuild { get; init; }
    public bool VerifyTests { get; init; }
    public bool ReviewWithCodex { get; init; }
    public bool QueuePaused { get; init; }
    public bool WaitForReview { get; init; }
    /// <summary>
    /// Ensures parallel dispatch is restricted to isolated checkouts.
    /// </summary>
    public void ValidateScheduling()
    {
        Policy.Validate();
        Policy.Languages.Validate(VerifyBuild, VerifyTests);
        if (Policy.AutoCommit && (!UseWorktrees || !VerifyBuild || !VerifyTests))
            throw new ArgumentException("Auto-commit requires isolated worktrees, build and test checks.");
        if (Policy.AutoMerge && (!Policy.AutoCommit || !Policy.FastForwardOnly || !Policy.RequireTests ||
            string.IsNullOrEmpty(Policy.TargetBranch) || MaxConcurrency != 1 || WaitForReview || ReviewWithCodex))
            throw new ArgumentException("Automatic merge needs auto-commit, one worker, a target branch, " +
                "fast-forward only, required test results and no manual or advisory review hold.");
        BranchTemplate.Expand(BranchPattern, Id.Value, Name);
        if (MaxConcurrency < 1 || MaxConcurrency > MAX_WORKERS || MaxConcurrency > 1 && !UseWorktrees)
            throw new ArgumentException($"Choose 1 to {MAX_WORKERS} workers. Parallel tasks require worktrees.");
    }

    /// <summary>
    /// Describes the selected tools without including host commands or credentials in the prompt.
    /// </summary>
    public string Guidance()
    {
        var tools = Policy.Languages.Components().Select(c => $"{c.Language} ({c.Preset}) in {c.Folder}");
        return $"Project language profiles: {string.Join(", ", tools)}\n" + Policy.Standards.Apply(Instructions);
    }

    public ExecutionPolicy Policy { get; init; } = new();
    public string BranchPattern { get; init; } = BranchTemplate.Default;
    public bool UseWorktrees { get; init; }
    public int MaxConcurrency { get; init; } = 1;

    private const int MAX_WORKERS = 8;
}
