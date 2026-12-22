using System.Collections.ObjectModel;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Tracks unread alerts and keeps pending question controls tied to the exact task snapshot.
/// </summary>
internal sealed class BoardInbox
{
    internal void Update(IReadOnlyDictionary<ProjectId, Project> owners, IEnumerable<WorkItem> items,
        Action<TaskAlert> notify, Action<WorkItem, Func<HumanReply>> respond)
    {
        var current = items.Where(t => t.Stage is Stage.Blocked or Stage.Review)
            .ToDictionary(t => t.Id, t => new TaskAlert(owners[t.ProjectId], t));
        _unread.RemoveWhere(id => !current.ContainsKey(id));
        foreach (var (id, alert) in current)
        {
            if (_alerts.TryGetValue(id, out var previous) && ReferenceEquals(previous.Item, alert.Item)) continue;
            if (!_initialized && !alert.Item.AwaitingInput) continue;
            _unread.Add(id);
            if (_initialized) notify(alert);
        }
        _initialized = true;
        foreach (var request in Requests.ToArray())
            if (!current.TryGetValue(request.Alert.Item.Id, out var alert) ||
                !ReferenceEquals(request.Alert.Item, alert.Item) || request.Alert.Project != alert.Project)
                Requests.Remove(request);
        var shown = Requests.Select(r => r.Alert.Item.Id).ToHashSet();
        foreach (var alert in current.Values.Where(a => !shown.Contains(a.Item.Id)))
        {
            var request = new AttentionRequest(alert, respond);
            if (alert.Item.AwaitingInput) Requests.Insert(0, request);
            else Requests.Add(request);
        }
        _alerts = current;
    }

    internal AttentionRequest? Next(WorkItemId? selected)
    {
        if (Requests.Count == 0) return null;
        var index = 0;
        while (index < Requests.Count && Requests[index].Alert.Item.Id != selected) index++;
        if (index == Requests.Count) return Requests[0];
        return Requests.Count == 1 ? null : Requests[(index + 1) % Requests.Count];
    }

    internal void Read(WorkItemId id) => _unread.Remove(id);

    internal ProjectLink[] Links(IReadOnlyList<Project> projects, ProjectId? selected) =>
        projects.Select(p => new ProjectLink(p, p.Id == selected,
            _alerts.Values.Count(a => a.Project.Id == p.Id && _unread.Contains(a.Item.Id)))).ToArray();

    internal ObservableCollection<AttentionRequest> Requests { get; } = [];

    private Dictionary<WorkItemId, TaskAlert> _alerts = [];
    private readonly HashSet<WorkItemId> _unread = [];
    private bool _initialized;
}
