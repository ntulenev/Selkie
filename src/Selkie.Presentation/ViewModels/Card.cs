using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Presentation of one task in its board lane.
/// </summary>
public sealed class Card : ObservableObject
{
    /// <summary>
    /// Creates a card whose selection can change without rebuilding the lane.
    /// </summary>
    /// <param name="task">
    /// Current durable task snapshot.
    /// </param>
    /// <param name="selected">
    /// Initial inspector selection.
    /// </param>
    /// <param name="policy">
    /// Project access policy.
    /// </param>
    public Card(WorkItem task, bool selected, ExecutionPolicy policy)
    {
        Task = task;
        _selected = selected;
        Policy = policy;
    }

    internal void RefreshPolicy(ExecutionPolicy policy)
    {
        var previous = Policy;
        Policy = policy;
        if (previous.Access == policy.Access && previous.RequireSandbox == policy.RequireSandbox) return;
        if (previous.FullAccessRestriction(Task.Workflow) != policy.FullAccessRestriction(Task.Workflow))
            OnPropertyChanged(nameof(Access));
    }

    internal void Explain(string reason)
    {
        if (_wait == reason) return;
        _wait = reason;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Hint));
    }

    internal string Hold => _wait.Length == 0 ? "" : $"Automatic start · {_wait}";
    public string Hint => _wait.Length == 0 ? Task.Description : Hold;

    public WorkItem Task { get; }
    public ExecutionPolicy Policy { get; private set; }
    public bool Selected { get => _selected; internal set => SetProperty(ref _selected, value); }

    public TaskAccess Access => new(Task, Policy);

    public string Status => Task.Stage switch
    {
        Stage.Todo => _wait.Length == 0 ? "Queued" : _wait,
        Stage.InProgress => "Running",
        Stage.Blocked => Task.Block.ToString(),
        Stage.Review => "Ready",
        _ => "Accepted"
    };

    private string _wait = "";
    private bool _selected;
}
