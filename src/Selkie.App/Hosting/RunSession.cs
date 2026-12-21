using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Coordinates independently named services and explicitly armed checkout automation.
/// </summary>
/// <param name="factory">
/// Trusted process launcher for this session.
/// </param>
internal sealed class RunSession(ILocalRunFactory factory) : IRunSession
{
    /// <inheritdoc/>
    public IRunHandle? Find(string root, string name) => _runs.GetValueOrDefault((root, name));
    /// <inheritdoc/>
    public bool Armed(string root, LaunchProfile profile) => _armed.ContainsKey((root, profile.Name));

    /// <inheritdoc/>
    public IEnumerable<LaunchProfile> Profiles(string root) =>
        _armed.Where(pair => pair.Key.Root == root).Select(pair => pair.Value)
            .Concat(_runs.Values.Where(r => r.Root == root && r.Running).Select(r => r.Profile));

    /// <inheritdoc/>
    public void DisarmAll()
    {
        Suites.Clear();
        _armed.Clear();
        _approvedAt.Clear();
    }

    /// <inheritdoc/>
    public void Arm(string root, LaunchProfile profile, bool enabled)
    {
        var key = (root, profile.Name);
        if (enabled && (Closing || _stopping is { IsCompleted: false }))
            throw new InvalidOperationException("Wait for service shutdown.");
        if (enabled)
        {
            _armed[key] = profile;
            _approvedAt[key] = DateTime.UtcNow;
        }
        else
        {
            _armed.Remove(key);
            _approvedAt.Remove(key);
        }
    }

    /// <inheritdoc/>
    public async Task Change(string root, LaunchProfile profile, bool launch, DateTime? approval = null)
    {
        if (Closing || _stopping is { IsCompleted: false })
            throw new InvalidOperationException("Wait for service shutdown.");
        TrimCompleted();
        var key = (root, profile.Name);
        if (!_busy.Add(key)) throw new InvalidOperationException("Service is changing state.");
        try
        {
            if (_runs.TryGetValue(key, out var current)) await current.Stop();
            if (!launch || Closing || approval != null && (_occupied.Contains(root) || _approvedAt.GetValueOrDefault(key) != approval)) return;
            var run = Factory.Start(root, profile);
            _runs[key] = run;
            Started?.Invoke(run);
        }
        finally { _busy.Remove(key); }
    }

    private void TrimCompleted()
    {
        if (_runs.Count <= RetainedRuns) return;
        var oldest = _runs.Where(pair => !pair.Value.NeedsStop && !_busy.Contains(pair.Key))
            .OrderByDescending(pair => pair.Value.Started).Skip(RetainedRuns).Select(pair => pair.Key).ToArray();
        foreach (var key in oldest) _runs.Remove(key);
    }

    /// <inheritdoc/>
    public async void Observe(IReadOnlyList<Project> projects, WorkItem[] items)
    {
        if (Closing || _stopping is { IsCompleted: false }) return;
        var previous = _states;
        _states = items.ToDictionary(i => i.Id, i => (i.Stage, i.Attempt));
        if (_armed.Count == 0) return;
        try
        {
            var owners = projects.ToDictionary(p => p.Id);
            _occupied = items.Where(i => i.Stage == Stage.InProgress || i.AwaitingInput)
                .Select(i => GitWorkspace.Location(owners[i.ProjectId], i)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var changes = items.Where(i => i.Stage is Stage.InProgress or Stage.Review or Stage.Done &&
                previous.GetValueOrDefault(i.Id) != (i.Stage, i.Attempt) &&
                (i.Stage == Stage.InProgress || previous.GetValueOrDefault(i.Id).Stage == Stage.InProgress ||
                    previous.GetValueOrDefault(i.Id).Attempt < i.Attempt) &&
                !(i.Stage == Stage.Done && previous.GetValueOrDefault(i.Id).Stage == Stage.Review));
            foreach (var task in changes)
            {
                var root = GitWorkspace.Location(owners[task.ProjectId], task);
                foreach (var (key, profile) in _armed.ToArray())
                {
                    if (key.Root != root || _armed.GetValueOrDefault(key) != profile) continue;
                    var completed = task.CompletedAt ?? DateTime.MinValue;
                    if (task.Stage != Stage.InProgress && (completed <= _approvedAt[key] || _occupied.Contains(root))) continue;
                    while (_busy.Contains(key) && !Closing) await Task.Delay(_poll);
                    if (Closing || _armed.GetValueOrDefault(key) != profile ||
                        task.Stage != Stage.InProgress && (completed <= _approvedAt[key] || _occupied.Contains(root)) ||
                        _states.GetValueOrDefault(task.Id) != (task.Stage, task.Attempt)) continue;
                    await Change(root, profile, task.Stage != Stage.InProgress, _approvedAt[key]);
                    Notice = $"{profile.Name} · {(task.Stage == Stage.InProgress ? "Stopped" : "Started")}";
                }
            }
        }
        catch (Exception ex) { Notice = ex.Message; }
    }

    /// <inheritdoc/>
    public Task Shutdown()
    {
        Closing = true;
        return StopAll();
    }

    /// <inheritdoc/>
    public Task StopAll()
    {
        if (_stopping is { IsCompleted: false }) return _stopping;
        DisarmAll();
        return _stopping = DrainAsync();
    }

    private async Task DrainAsync()
    {
        while (_busy.Count > 0) await Task.Delay(_poll);
        var pending = _runs.Values.Where(run => run.NeedsStop).ToArray();
        await Task.WhenAll(pending.Select(run => run.Stop()));
        TrimCompleted();
    }

    /// <inheritdoc/>
    public void Validate(string root, LaunchProfile profile) =>
        LocalRun.Command(root, profile, profile.Command);

    /// <inheritdoc/>
    public async Task<bool> ReadyAsync(IRunHandle run, CancellationToken token)
    {
        if (!LoopbackEndpoint.Accepts(run.Url)) throw new ArgumentException("Expected a loopback URL.");
        var url = new Uri(run.Url);
        for (var attempt = 0; attempt < READY_TRIES && run.Running; attempt++)
        {
            token.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(_delay);
            using var client = new System.Net.Sockets.TcpClient();
            try
            {
                await client.ConnectAsync(url.DnsSafeHost, url.Port, timeout.Token);
                return run.Running;
            }
            catch (Exception error) when (error is System.Net.Sockets.SocketException or OperationCanceledException)
            {
                await Task.Delay(_delay, token);
            }
        }
        return false;
    }

    public ILocalRunFactory Factory { get; } = factory;
    public event Action<IRunHandle>? Started;
    public string Notice { get; set; } = "";
    public System.Collections.Concurrent.ConcurrentDictionary<string, AcceptanceSuite> Suites { get; } =
        new(StringComparer.OrdinalIgnoreCase);
    public int ArmedCount => _armed.Count + Suites.Count;
    public bool Busy => _busy.Count > 0 || _stopping is { IsCompleted: false };
    public bool Closing { get; private set; }
    public bool NeedsStop => _runs.Values.Any(r => r.NeedsStop);
    public int Running => _runs.Values.Count(r => r.Running);
    public IEnumerable<IRunHandle> Services
    {
        get
        {
            TrimCompleted();
            return _runs.Values.ToArray();
        }
    }

    private const int RetainedRuns = 24;

    private const int READY_TRIES = 60;
    private static readonly TimeSpan _delay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(100);
    private Task? _stopping;
    private HashSet<string> _occupied = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<WorkItemId, (Stage Stage, int Attempt)> _states = [];
    private readonly Dictionary<(string Root, string Name), IRunHandle> _runs = [];
    private readonly HashSet<(string Root, string Name)> _busy = [];
    private readonly Dictionary<(string Root, string Name), DateTime> _approvedAt = [];
    private readonly Dictionary<(string Root, string Name), LaunchProfile> _armed = [];
}
