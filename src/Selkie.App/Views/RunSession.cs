using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation;

namespace Selkie.App.Views;

/// <summary>
/// Coordinates independently named services and explicitly armed checkout automation.
/// </summary>
internal sealed class RunSession
{
    internal LocalRun? Find(string root, string name) => _runs.GetValueOrDefault((root, name));
    internal bool Armed(string root, LaunchProfile profile) => _armed.ContainsKey((root, profile.Name));

    internal IEnumerable<LaunchProfile> Profiles(string root) =>
        _armed.Where(pair => pair.Key.Root == root).Select(pair => pair.Value)
            .Concat(_runs.Values.Where(r => r.Root == root && r.Running).Select(r => r.Profile));

    internal void DisarmAll()
    {
        _armed.Clear();
        _approvedAt.Clear();
    }

    internal void Arm(string root, LaunchProfile profile, bool enabled)
    {
        var key = (root, profile.Name);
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

    internal async Task Change(string root, LaunchProfile profile, bool launch, DateTime? approval = null)
    {
        var key = (root, profile.Name);
        if (!_busy.Add(key)) throw new InvalidOperationException("Service is changing state.");
        try
        {
            if (_runs.TryGetValue(key, out var current)) await current.Stop();
            if (!launch || Closing || approval != null && _approvedAt.GetValueOrDefault(key) != approval) return;
            var run = new LocalRun(root, profile);
            run.Start();
            _runs[key] = run;
        }
        finally { _busy.Remove(key); }
    }

    internal async void Observe(IReadOnlyList<Project> projects, WorkItem[] items)
    {
        if (Closing) return;
        var previous = _states;
        _states = items.ToDictionary(i => i.Id.Value, i => (i.Stage, i.Attempt));
        if (_armed.Count == 0) return;
        try
        {
            var owners = projects.ToDictionary(p => p.Id);
            var changes = items.Where(i => i.Stage is Stage.InProgress or Stage.Review or Stage.Done &&
                previous.GetValueOrDefault(i.Id.Value) != (i.Stage, i.Attempt) &&
                (i.Stage == Stage.InProgress || previous.GetValueOrDefault(i.Id.Value).Stage == Stage.InProgress ||
                    previous.GetValueOrDefault(i.Id.Value).Attempt < i.Attempt) &&
                !(i.Stage == Stage.Done && previous.GetValueOrDefault(i.Id.Value).Stage == Stage.Review));
            foreach (var task in changes)
            {
                var root = GitWorkspace.Location(owners[task.ProjectId], task);
                foreach (var (key, profile) in _armed.ToArray())
                {
                    if (key.Root != root || _armed.GetValueOrDefault(key) != profile) continue;
                    var completed = task.CompletedAt ?? DateTime.MinValue;
                    if (task.Stage != Stage.InProgress && completed <= _approvedAt[key]) continue;
                    while (_busy.Contains(key) && !Closing) await Task.Delay(_poll);
                    if (Closing || _armed.GetValueOrDefault(key) != profile ||
                        task.Stage != Stage.InProgress && completed <= _approvedAt[key] ||
                        _states.GetValueOrDefault(task.Id.Value) != (task.Stage, task.Attempt)) continue;
                    await Change(root, profile, task.Stage != Stage.InProgress, _approvedAt[key]);
                    Notice = $"{profile.Name} · {(task.Stage == Stage.InProgress ? "Stopped" : "Started")}";
                }
            }
        }
        catch (Exception ex) { Notice = ex.Message; }
    }

    internal async Task Shutdown()
    {
        Closing = true;
        DisarmAll();
        while (_busy.Count > 0) await Task.Delay(_poll);
        await Task.WhenAll(_runs.Values.ToArray().Select(r => r.Stop()));
    }

    internal string Notice { get; set; } = "";
    internal int ArmedCount => _armed.Count;
    internal bool Busy => _busy.Count > 0;
    internal bool Closing { get; private set; }
    internal int Running => _runs.Values.Count(r => r.Running);
    internal IEnumerable<LocalRun> Services => _runs.Values;

    private static readonly TimeSpan _poll = TimeSpan.FromMilliseconds(100);
    private Dictionary<Guid, (Stage Stage, int Attempt)> _states = [];
    private readonly Dictionary<(string Root, string Name), LocalRun> _runs = [];
    private readonly HashSet<(string Root, string Name)> _busy = [];
    private readonly Dictionary<(string Root, string Name), DateTime> _approvedAt = [];
    private readonly Dictionary<(string Root, string Name), LaunchProfile> _armed = [];
}
