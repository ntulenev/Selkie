namespace Selkie.Presentation;

/// <summary>
/// A reusable local HTTP request or MCP invocation. Authorization headers are never persisted.
/// </summary>
public sealed record SavedRequest
{
    /// <summary>
    /// Rejects oversized bodies, remote addresses and unsupported operations.
    /// </summary>
    public void Validate()
    {
        if (Expect == null || Expect.Length > MaxLabel || Name == null || Name.Length > MaxLabel || Body == null || Body.Length > MaxBody ||
            Tool == null || Tool.Length > MaxLabel ||
            !Uri.TryCreate(Address, UriKind.Absolute, out var uri) || !uri.IsLoopback ||
            uri.UserInfo.Length != 0 || uri.Scheme is not ("http" or "https") ||
            !Operations.Contains(Method))
            throw new ArgumentException("Choose a local HTTP(S) URL, a supported method and up to 128 KiB of text.");
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => Name;
    public string Name { get; init; } = "";
    public string Method { get; init; } = "GET";
    public string Address { get; init; } = "";
    public string Tool { get; init; } = "";
    public string Expect { get; init; } = "";
    public string Body { get; init; } = "";
    public static IReadOnlyList<string> Operations { get; } =
        ["GET", "POST", "PUT", "PATCH", "DELETE", "OpenAPI", "MCP list", "MCP call"];
    private const int MaxBody = 128 * 1024;
    private const int MaxLabel = 256;
}
