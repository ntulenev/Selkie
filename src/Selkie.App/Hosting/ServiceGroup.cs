using System.Net;
using System.Net.Sockets;
using System.Text;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Validates service dependencies and resolves secret references for one trusted local checkout.
/// </summary>
internal static class ServiceGroup
{
    internal static List<LaunchProfile> Order(IEnumerable<LaunchProfile> profiles)
    {
        var members = new Dictionary<string, LaunchProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles.Where(p => p.Grouped))
            if (!members.TryAdd(profile.Name, profile))
                throw new ArgumentException($"Rename a duplicate service profile: {profile.Name}.");
        var ordered = new List<LaunchProfile>();
        var pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (members.Count == 0) throw new ArgumentException("Save a profile with Include in environment enabled.");
        foreach (var profile in members.Values) Visit(profile);
        return ordered;

        void Visit(LaunchProfile profile)
        {
            if (ordered.Contains(profile)) return;
            if (!pending.Add(profile.Name)) throw new ArgumentException($"Circular dependency at {profile.Name}.");
            foreach (var name in profile.After.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                Visit(members.GetValueOrDefault(name) ?? throw new ArgumentException($"Missing service {name}."));
            pending.Remove(profile.Name);
            ordered.Add(profile);
        }
    }

    internal static Guid Key(string root, LaunchProfile profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.SecretName);
        if (profile.SecretName.Contains('=') || profile.SecretName.Any(char.IsWhiteSpace))
            throw new ArgumentException("Enter a single environment variable name.");
        var bytes = Encoding.UTF8.GetBytes($"Service\0{root}\0{profile.Name}\0{profile.SecretName}");
        return new Guid(System.Security.Cryptography.SHA256.HashData(bytes).AsSpan(0, GuidSize));
    }

    internal static int Available(int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        try
        {
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        catch (SocketException) { throw new ArgumentException($"Port {port} is busy. Choose a free port."); }
        finally { listener.Stop(); }
    }

    private const int GuidSize = 16;
}
