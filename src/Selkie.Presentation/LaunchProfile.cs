namespace Selkie.Presentation;

/// <summary>
/// A named local command. Automatic execution is never persisted.
/// </summary>
public sealed record LaunchProfile
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => Name;
    public string Name { get; init; } = "Custom";
    public string Command { get; init; } = "";
    public string Folder { get; init; } = ".";
    public string Variables { get; init; } = "";
    public string Url { get; init; } = "";
    public bool Preview { get; init; } = true;
    public string After { get; init; } = "";
    public string SecretName { get; init; } = "";
    public bool Grouped { get; init; }
    public string StopCommand { get; init; } = "";
}
