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
    public bool QueuePaused { get; init; }
    public bool WaitForReview { get; init; }
    public int MaxConcurrency
    {
        get => 1;
        init
        {
            if (value != 1) throw new ArgumentException("Only one active task per repository is supported.");
        }
    }
}
