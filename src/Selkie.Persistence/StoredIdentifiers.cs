using System.Text.Json;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Preserves the original GUID string encoding for typed board and workspace keys.
/// </summary>
public static class StoredIdentifiers
{
    /// <summary>
    /// Creates serializer options with explicit converters for saved identifiers.
    /// </summary>
    /// <param name="strict">
    /// Whether to enforce nullable annotations when reading workspace settings.
    /// </param>
    public static JsonSerializerOptions Options(bool strict = false) => new()
    {
        RespectNullableAnnotations = strict,
        Converters =
        {
            new StoredKey<WorkItemId>(value => new WorkItemId(value), id => id.Value),
            new StoredKey<ProjectId>(value => new ProjectId(value), id => id.Value)
        }
    };
}
