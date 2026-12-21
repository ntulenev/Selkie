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

    /// <summary>
    /// Selects changed components with dependents and their prerequisites. Unknown scope runs everything.
    /// </summary>
    /// <param name="paths">
    /// Complete set of checkout-relative pending paths.
    /// </param>
    public IReadOnlyList<LanguageProfile> Affected(IEnumerable<string> paths)
    {
        var all = Components().ToArray();
        if (!AffectedOnly) return all;
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            var owner = all.Where(c => path.StartsWith(c.Folder + "/", StringComparison.OrdinalIgnoreCase))
                .MaxBy(c => c.Folder.Length);
            if (owner == null) return all;
            selected.Add(owner.Folder);
        }
        if (selected.Count == 0) return all;
        if (all.Any(c => c.Folder == ".")) selected.Add(".");
        foreach (var component in all)
            if (component.Dependencies().Any(selected.Contains)) selected.Add(component.Folder);
        foreach (var component in all.Reverse())
            if (selected.Contains(component.Folder)) selected.UnionWith(component.Dependencies());
        return all.Where(c => selected.Contains(c.Folder)).ToArray();
    }

    /// <summary>
    /// Creates a full check for release or integration regardless of pending changes.
    /// </summary>
    public LanguagePlan Full() => this with { AffectedOnly = false };

    public LanguageProfile Main { get; init; } = new();
    public ImmutableArray<LanguageProfile> Additional { get; init; } = [];
    public bool RestoreFirst { get; init; }
    public bool AffectedOnly { get; init; }
    public const int Limit = 24;
}
