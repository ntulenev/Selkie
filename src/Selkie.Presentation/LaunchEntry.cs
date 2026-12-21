namespace Selkie.Presentation;

/// <summary>
/// Retains local service start metadata without command arguments, output or environment variables.
/// </summary>
public sealed record LaunchEntry
{
    public required string Name { get; init; }
    public required string Root { get; init; }
    public required DateTime Started { get; init; }
}
