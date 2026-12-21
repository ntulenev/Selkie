using System.Net.NetworkInformation;
using Selkie.App.Hosting;
using Selkie.Models.Projects;
using Selkie.Presentation;

namespace Selkie.App.Views;

/// <summary>
/// Orchestrates environment restore, ordered startup, readiness and reverse-order rollback.
/// </summary>
/// <param name="services">
/// Shared session that owns running services.
/// </param>
/// <param name="project">
/// Project with configured component commands.
/// </param>
/// <param name="notice">
/// Receives progress messages.
/// </param>
internal sealed class ServicesViewModel(IRunSession services, Project project, Action<string> notice)
{
    internal string? Health(string root, string name) => _health.GetValueOrDefault((root, name));
    internal void Clear((string Root, string Name) key) => _health.Remove(key);

    internal async Task LaunchAsync(string root, List<LaunchProfile> profiles, List<LaunchProfile> restore,
        Func<LaunchProfile?, Task> openPreview, CancellationToken token)
    {
        var started = new Stack<LaunchProfile>();
        try
        {
            ValidatePorts(root, profiles);
            foreach (var command in restore) services.Validate(root, command);
            if (restore.Count != 0) await RestoreAsync(root, restore, token);
            foreach (var profile in profiles)
            {
                token.ThrowIfCancellationRequested();
                var previous = services.Find(root, profile.Name);
                try { await StartService(root, profile, false, token); }
                finally
                {
                    if (services.Find(root, profile.Name) is { } run && run != previous)
                        started.Push(profile);
                }
            }
            token.ThrowIfCancellationRequested();
            var preview = profiles.LastOrDefault(p => p.Preview && p.Url.Length > 0) ??
                profiles.LastOrDefault(p => p.Url.Length > 0);
            await openPreview(preview);
        }
        catch (Exception error)
        {
            var issues = new List<string> { error.GetBaseException().Message };
            foreach (var service in started)
            {
                try { await services.Change(root, service, false); }
                catch (Exception ex) { issues.Add($"Check {service.Name} manually. {ex.GetBaseException().Message}"); }
            }
            throw new InvalidOperationException(string.Join("\n", issues));
        }
    }

    internal List<LaunchProfile> RestoreCommands() =>
        project.Policy.Languages.Components().Where(c => !string.IsNullOrWhiteSpace(c.Restore))
            .Select(c => new LaunchProfile { Name = $"Restore {c.Folder}", Command = c.Restore, Folder = c.Folder })
            .ToList();

    internal async Task RestoreAsync(string root, List<LaunchProfile> commands, CancellationToken token)
    {
        foreach (var command in commands)
        {
            token.ThrowIfCancellationRequested();
            notice(command.Name);
            var run = services.Factory.Start(root, command);
            try { await run.Completion.WaitAsync(RestoreLimit, token); }
            finally { await run.Stop(); }
            if (run.Status != "Exit 0")
            {
                RestoreResult = run.Output;
                throw new InvalidOperationException($"{command.Name} · {run.Status}");
            }
        }
        RestoreResult = "Dependencies restored.";
        notice(RestoreResult);
    }

    internal void ValidatePorts(string root, IEnumerable<LaunchProfile> ordered)
    {
        var ports = new HashSet<int>();
        foreach (var profile in ordered)
        {
            services.Validate(root, profile);
            if (profile.Url.Length == 0) continue;
            var port = new Uri(profile.Url).Port;
            if (!ports.Add(port)) throw new ArgumentException($"Duplicate port {port}.");
            if (services.Find(root, profile.Name)?.Running != true &&
                IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(ep => ep.Port == port))
                throw new ArgumentException($"Port {port} is already listening.");
        }
    }

    internal async Task StartService(string root, LaunchProfile profile, bool retry, CancellationToken token)
    {
        var key = (root, profile.Name);
        var run = services.Find(root, profile.Name);
        notice($"Starting {profile.Name}…");
        if (run?.Running == true && run.Profile != profile)
            throw new InvalidOperationException($"Stop the previous {profile.Name} configuration first.");
        if (run?.Running != true || retry && _health.GetValueOrDefault(key) == "Failed")
        {
            await services.Change(root, profile, true);
            run = services.Find(root, profile.Name) ?? throw new InvalidOperationException(profile.Name);
        }
        _health[key] = "Starting";
        if (profile.Url.Length != 0 && !await services.ReadyAsync(run, token) || !run.Running)
        {
            _health[key] = "Failed";
            throw new InvalidOperationException($"{profile.Name} failed to start. Inspect the log.");
        }
        _health[key] = profile.Url.Length > 0 ? "TCP ready at startup" : "Started without a probe";
    }

    private static readonly TimeSpan RestoreLimit = TimeSpan.FromMinutes(15);
    internal string RestoreResult { get; private set; } = "";
    private readonly Dictionary<(string Root, string Name), string> _health = [];
}
