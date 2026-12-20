namespace Selkie.Models.Projects;

/// <summary>
/// Repository and execution defaults shared by its tasks.
/// </summary>
public sealed record Project
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }
    public required string Path { get; init; }
    public string Model { get; init; } = "";
    public string Effort { get; init; } = "";
    public string Instructions { get; init; } = "";
    public int MaxConcurrency { get; init; } = 1;
}
