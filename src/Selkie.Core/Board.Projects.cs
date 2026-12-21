using Selkie.Models.Ideas;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Registers a newly initialized repository and its optional starting idea.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public async Task CreateProjectAsync(Project project, Idea? idea, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.ValidateScheduling();
        if (idea != null && (idea.ProjectId != project.Id || idea.Revision != 0 ||
            idea.Draft.ThreadId != null || !idea.Draft.TaskIds.IsEmpty || !idea.Draft.Messages.IsEmpty ||
            !idea.Draft.Proposal.IsEmpty || string.IsNullOrWhiteSpace(idea.Draft.Input)))
            throw new ArgumentException("Provide an unsent idea for the new project.");
        var first = idea?.Next();
        lock (_gate) EnsureNewProject(project);
        var setup = project.Policy.Starter;
        var cards = setup is { Plan: true } ? StarterPlan(project, setup) : [];
        if (cards.Count > 0) project = project with { QueuePaused = true };
        await _git.InitializeAsync(project.Path, token, setup);
        try
        {
            lock (_gate)
            {
                EnsureNewProject(project);
                _store.Register(project, first, cards);
                foreach (var card in cards) _items.Add(card.Id, card);
                _projects.Add(project.Id, project);
                Publish();
            }
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"Created {project.Path}. Open it as an existing repository " +
                $"to retry registration. {error.Message}", error);
        }
    }

    private static List<WorkItem> StarterPlan(Project project, ProjectSetup setup)
    {
        var cards = new List<WorkItem>();
        void Add(string title, string goal)
        {
            var card = new WorkItem(project.Id, title).Edit(title, setup.Brief() + "\n\n" + goal, Priority.Normal);
            if (cards.Count > 0) card = card.WithDependencies([cards[^1].Id]);
            cards.Add(card.Place(cards.Count + 1));
        }
        Add("Build the first use case", "Implement the main user flow using the requested architecture. Add tests.");
        if (setup.Database != "None") Add($"Connect {setup.Database}", "Add storage, migrations and integration tests.");
        if (setup.Authentication != "None") Add($"Configure {setup.Authentication}", "Protect the API and test denial.");
        if (setup.Frontend) Add("Build a React client", "Use TypeScript. Cover loading, success and error states.");
        Add("Verify the prototype", "Run checks and document how to launch and exercise the complete flow.");
        return cards;
    }

    private void EnsureNewProject(Project project)
    {
        if (_closing || _projects.ContainsKey(project.Id) || _projects.Values.Any(p => p.Path == project.Path))
            throw new InvalidOperationException("The board is closing or this repository is already registered.");
    }
}
