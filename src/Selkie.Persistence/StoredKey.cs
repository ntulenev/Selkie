using System.Text.Json;
using System.Text.Json.Serialization;

namespace Selkie.Persistence;

/// <summary>
/// Maps one domain key to legacy GUID values and JSON dictionary keys.
/// </summary>
/// <param name="create">
/// Creates a checked domain identifier.
/// </param>
/// <param name="unwrap">
/// Reads the stored GUID from an identifier.
/// </param>
internal sealed class StoredKey<T>(Func<Guid, T> create, Func<T, Guid> unwrap) : JsonConverter<T> where T : class
{
    /// <inheritdoc/>
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        create(reader.GetGuid());

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(unwrap(value));

    /// <inheritdoc/>
    public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Guid.TryParseExact(reader.GetString(), "D", out var value) ? create(value) : throw new JsonException();

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WritePropertyName(unwrap(value).ToString("D"));
}
