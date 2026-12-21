using System.Collections.Immutable;

namespace Selkie.Models.Projects;

/// <summary>
/// Stores a main language and dependency-ordered components alongside the existing project policy.
/// </summary>
public sealed record LanguagePlan
{
    /// <summary>
    /// Rejects inconsistent commands and dependencies before saving or running the plan.
    /// </summary>
    /// <param name="build">
    /// Whether a build is required.
    /// </param>
    /// <param name="test">
    /// Whether a test run is required.
    /// </param>
    public void Validate(bool build = false, bool test = false)
    {
        if (Additional.IsDefault || Additional.Length >= Limit)
            throw new ArgumentException($"Configure at most {Limit} components.");
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Components())
        {
            ArgumentNullException.ThrowIfNull(item);
            item.Validate();
            if (item.Dependencies().Any(d => !known.Contains(d)))
                throw new ArgumentException($"Dependencies of {item.Folder} must appear earlier in the list.");
            if (!known.Add(item.Folder)) throw new ArgumentException($"Duplicate folder {item.Folder}.");
            if (build && string.IsNullOrWhiteSpace(item.Build) || test && string.IsNullOrWhiteSpace(item.Test) ||
                RestoreFirst && string.IsNullOrWhiteSpace(item.Restore))
                throw new ArgumentException($"Provide commands for the enabled checks in {item.Folder}.");
        }
    }

    /// <summary>
    /// Enumerates components in execution order.
    /// </summary>
    public IEnumerable<LanguageProfile> Components() => Additional.Prepend(Main);

    public LanguageProfile Main { get; init; } = new();
    public ImmutableArray<LanguageProfile> Additional { get; init; } = [];
    public bool RestoreFirst { get; init; }
    public bool AffectedOnly { get; init; }
    public const int Limit = 24;
}
