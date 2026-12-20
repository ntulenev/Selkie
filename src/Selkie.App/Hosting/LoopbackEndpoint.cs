namespace Selkie.App.Hosting;

/// <summary>
/// Restricts previews and readiness checks to local web endpoints.
/// </summary>
internal static class LoopbackEndpoint
{
    internal static bool Accepts(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.IsLoopback && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;
}
