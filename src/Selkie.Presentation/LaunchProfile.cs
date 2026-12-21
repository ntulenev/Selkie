namespace Selkie.Presentation;

/// <summary>
/// A named local command. Automatic execution is never persisted.
/// </summary>
public sealed record LaunchProfile
{
    /// <summary>
    /// Rejects names that would collide when resolving service dependencies.
    /// </summary>
    /// <param name="profiles">
    /// Profiles in the current project.
    /// </param>
    /// <param name="name">
    /// Trimmed name being saved.
    /// </param>
    public static void CheckName(IEnumerable<LaunchProfile> profiles, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (profiles.Any(p => p.Name != name && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A profile with that name already exists. Use the same casing or choose another name.");
    }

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
