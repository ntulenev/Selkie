namespace Selkie.Presentation.ViewModels;

/// <summary>
/// A directory in a commit, with its unfiltered count. A null path selects the entire commit.
/// </summary>
public sealed record DirectoryGroup
{
    public required string? Path { get; init; }
    public required int Count { get; init; }
    public string Label => $"{Path switch { null => "All folders", "" => "(root)", _ => Path }} · {Count}";
}
