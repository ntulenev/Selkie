using System.Text.Json;
using System.Text.Json.Serialization;

namespace Selkie.Models.Projects;

/// <summary>
/// Defines the portable profile format. It cannot grant permissions or enable project verification.
/// </summary>
public sealed record ProfileTemplate
{
    /// <summary>
    /// Reads a compatible template into a draft without executing commands.
    /// </summary>
    /// <param name="json">
    /// UTF-8 profile template, including its format version.
    /// </param>
    public static LanguagePlan Parse(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaxBytes) throw new ArgumentException("Profile template is too large.");
        var file = JsonSerializer.Deserialize<ProfileTemplate>(json, _options);
        if (file?.Version != Current || file.Plan == null)
            throw new ArgumentException("Unsupported profile template version.");
        file.Plan.Validate();
        return file.Plan;
    }

    /// <summary>
    /// Exports a validated language plan for review on another project.
    /// </summary>
    /// <param name="plan">
    /// Commands, relative folders and component relationships.
    /// </param>
    public static byte[] Export(LanguagePlan plan)
    {
        plan.Validate();
        var data = JsonSerializer.SerializeToUtf8Bytes(new ProfileTemplate { Version = Current, Plan = plan }, _options);
        if (data.Length > MaxBytes) throw new ArgumentException("Profile template is too large.");
        return data;
    }

    public required int Version { get; init; }
    public required LanguagePlan Plan { get; init; }
    public const int MaxBytes = 1024 * 1024;
    private const int Current = 1;
    private static readonly JsonSerializerOptions _options = new()
        { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
}
