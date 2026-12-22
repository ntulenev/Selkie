using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Maintains lane and card identity across selection, task transitions and unrelated board refreshes.
/// </summary>
internal sealed class BoardLanes
{
    internal Lane[] Update(Project? project, WorkItem[] tasks, WorkItemId? selection)
    {
        var policy = project?.Policy;
        if (_project == project?.Id && policy != null && !ReferenceEquals(_policy, policy))
            foreach (var card in _cards.Values) card.RefreshPolicy(policy);
        _policy = policy;
        if (_project != project?.Id || _lanes.Length == 0 || !tasks.SequenceEqual(_previous))
        {
            var next = tasks.ToDictionary(t => t.Id, t =>
                _cards.TryGetValue(t.Id, out var card) && ReferenceEquals(card.Task, t)
                    ? card : new Card(t, false, policy!));
            var groups = tasks.ToLookup(t => t.Stage, t => next[t.Id]);
            if (_lanes.Length == 0 || _project != project?.Id)
                _lanes = Enum.GetValues<Stage>().Select(stage => new Lane(
                    _names[(int)stage], _colors[(int)stage], groups[stage].ToArray())).ToArray();
            else
                foreach (var stage in Enum.GetValues<Stage>()) _lanes[(int)stage].Update(groups[stage].ToArray());
            _cards = next;
            _project = project?.Id;
            _previous = tasks;
        }

        var current = selection == null ? null : _cards.GetValueOrDefault(selection);
        if (_selected != current)
        {
            if (_selected != null) _selected.Selected = false;
            if (current != null) current.Selected = true;
            _selected = current;
        }
        return _lanes;
    }

    internal void Explain(Project project, IEnumerable<WorkItem> items, DispatchStatus status)
    {
        var all = items.ToDictionary(item => item.Id);
        var workers = all.Values.Where(t => t.Stage == Stage.InProgress || t.AwaitingInput).ToArray();
        var scope = status.Plan?.Cards.ToHashSet();
        var hold = QueuePolicy.Evaluate(project, all.Values, workers.Length, status.Plan?.Mode, scope);
        foreach (var card in _lanes[(int)Stage.Todo].Cards) card.Explain(Reason(card.Task));

        string Reason(WorkItem task)
        {
            if (QueuePolicy.UnfinishedPrerequisite(task, all) is { } id)
                return all.TryGetValue(id, out var dependency)
                    ? $"Waiting for prerequisites · {dependency.Title}" : "Waiting for prerequisites";
            if (hold == QueueHold.Paused) return "Project paused";
            if (scope != null && !scope.Contains(task.Id)) return "Outside active plan";
            if (status.Hold.Length != 0) return status.Hold;
            if (hold == QueueHold.Review) return "Waiting for review";
            if (hold == QueueHold.PlanAttention) return "Plan needs attention";
            if (hold == QueueHold.PriorStep) return "Waiting for prior step";
            if (hold == QueueHold.WorkerLimit || status.ProjectBusy) return "Project worker limit";
            return QueuePolicy.CanShare(project, task, workers) ? "" : "Shared checkout or files";
        }
    }

    internal string SelectedHold => _selected?.Hold ?? "";

    private static readonly string[] _names = ["TODO", "In Progress", "Blocked", "Review", "Done"];
    private static readonly string[] _colors = ["#9DAEC7", "#42DCE7", "#FBAB76", "#BEA4FF", "#61DDB0"];
    private Dictionary<WorkItemId, Card> _cards = [];
    private WorkItem[] _previous = [];
    private Lane[] _lanes = [];
    private ProjectId? _project;
    private ExecutionPolicy? _policy;
    private Card? _selected;
}
