using System.Collections.Immutable;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Ideas;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Core;

/// <summary>
/// Coordinates read-only design conversations and the explicit handoff to the scheduler.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public IReadOnlyList<Idea> Ideas(ProjectId project) => _store.Ideas(project);

    /// <inheritdoc/>
    public Idea SaveIdea(Idea idea)
    {
        lock (_gate)
        {
            if (_closing || !_projects.ContainsKey(idea.ProjectId))
                throw new InvalidOperationException("Open a registered project first.");
            var next = idea.Next();
            _store.SaveIdea(next, [], null);
            return next;
        }
    }

    /// <inheritdoc/>
    public async Task<Idea> DiscussAsync(Idea idea, IReadOnlyDictionary<string, Workflow>? workflows,
        CancellationToken token)
    {
        var draft = idea.Draft;
        draft.Validate();
        if (string.IsNullOrWhiteSpace(draft.Input) && draft.Files.IsEmpty &&
            (workflows == null || draft.Messages.IsEmpty))
            throw new ArgumentException("Describe the idea or attach a reference first.");
        Project project;
        WorkItem[] linked;
        lock (_gate)
        {
            project = _projects[idea.ProjectId];
            linked = draft.TaskIds.Select(id => _items.GetValueOrDefault(id))
                .OfType<WorkItem>().ToArray();
        }
        if (!_repositories.Exists(project.Path)) throw new DirectoryNotFoundException(project.Path.Value);
        if (_probe != null && project.Policy.RequireSandbox)
        {
            var results = await _probe.InspectAsync(project, token);
            if (results.FirstOrDefault(r => r.Blocks) is { } stop)
                throw new InvalidOperationException($"{stop.Name} · {stop.Detail}");
        }

        var context = await ContextAsync(project, $"{draft.Title} {draft.Input}", token);
        var guidance = project.Guidance();
        var prompt = IdeaPlanner.Prompt(draft, linked, guidance, context, workflows?.Keys);
        var thread = draft.ThreadId;
        var analysis = Attempt.Analysis(project, prompt);
        var request = analysis with
        {
            Profile = draft.Architect,
            StageThread = thread,
            Item = analysis.Item.WithAttachments(draft.Files),
            Thread = id =>
            {
                if (thread != null && thread != id) throw new InvalidOperationException("Unexpected idea thread.");
                thread = id;
            },
            Limits = windows =>
            {
                lock (_gate)
                {
                    _limits = windows.ToImmutableArray();
                    ScheduleReset();
                    Interlocked.Increment(ref _revision);
                }
            }
        };
        var answer = await _agent.ExecuteAsync(request, token);
        token.ThrowIfCancellationRequested();
        ArgumentException.ThrowIfNullOrWhiteSpace(answer);
        var messages = draft.Messages;
        if (!string.IsNullOrWhiteSpace(draft.Input) || !draft.Files.IsEmpty)
            messages = messages.Add(new IdeaMessage { Speaker = "You", Text = draft.Input, Files = draft.Files });
        var proposal = workflows == null ? draft.Proposal :
            IdeaPlanner.Resolve(_responses.ReadPlan(answer), workflows, project.Policy.DefaultWorkflow);
        var response = workflows == null ? answer : $"Proposed {proposal.Length} tasks.\n\n" +
            string.Join("\n", proposal.Select((card, index) => $"{index + 1}. {card.Title}"));
        messages = messages.Add(new IdeaMessage { Speaker = draft.Architect.Name, Text = response });
        var updated = draft with
        {
            Messages = messages, ThreadId = thread, Proposal = proposal, Input = "", Files = []
        };
        return SaveIdea(idea with { Draft = updated });
    }

    /// <inheritdoc/>
    public Idea ApproveIdea(Idea idea, bool start, IReadOnlySet<int>? fullAccessRows = null)
    {
        lock (_gate)
        {
            using var batch = GroupChanges();
            if (_closing || idea.Revision == 0 || idea.Draft.Proposal.IsEmpty)
                throw new InvalidOperationException("Save and review a plan before creating tasks.");
            if (start && _planExecution.Current != null)
                throw new InvalidOperationException("Switch to global scheduling first or choose Create tasks.");
            var project = _projects[idea.ProjectId];
            if (_gitBusy.Contains(project.Id)) throw new InvalidOperationException("Wait for Git to finish.");
            var cards = new List<WorkItem>();
            var last = _items.Values.Select(t => t.Position).DefaultIfEmpty().Max();
            var grants = fullAccessRows?.ToImmutableHashSet() ?? [];
            if (grants.Any(number => number < 1 || number > idea.Draft.Proposal.Length))
                throw new ArgumentException("Review the task numbers before granting access.");
            foreach (var row in idea.Draft.Proposal)
            {
                var number = cards.Count + 1;
                var card = row.Build(project.Id, cards);
                if (grants.Contains(number))
                {
                    if (project.Policy.FullAccessRestriction(row.Workflow) is { } reason)
                        throw new InvalidOperationException($"Task {number} · {reason}");
                    card = card.WithFullAccess(true);
                }
                cards.Add(card.Place(checked(++last)));
            }
            TaskDependencies.Validate(cards, _items);
            var draft = idea.Draft with
            {
                TaskIds = idea.Draft.TaskIds.AddRange(cards.Select(t => t.Id)),
                Messages = idea.Draft.Messages.Add(new IdeaMessage
                {
                    Speaker = "Selkie", Text = $"Created {cards.Count} tasks from the approved proposal."
                }),
                Proposal = []
            };
            var accepted = (idea with { Draft = draft }).Next();
            var pause = !start && (_running || project.QueuePaused);
            var change = pause == project.QueuePaused ? null : project with { QueuePaused = pause };
            _store.SaveIdea(accepted, cards, change);
            if (change != null) _projects[project.Id] = change;
            foreach (var item in cards) _items.Add(item.Id, item);
            Publish();
            if (start)
            {
                DispatchError = "";
                _running = true;
                Dispatch();
            }
            return accepted;
        }
    }
}
