using Selkie.Models.Ideas;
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
        await _git.InitializeAsync(project.Path, token);
        try
        {
            lock (_gate)
            {
                EnsureNewProject(project);
                _store.Register(project, first);
                _projects.Add(project.Id, project);
                _stateRevision++;
                _revision++;
            }
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"Created {project.Path}. Open it as an existing repository " +
                $"to retry registration. {error.Message}", error);
        }
    }

    private void EnsureNewProject(Project project)
    {
        if (_closing || _projects.ContainsKey(project.Id) || _projects.Values.Any(p => p.Path == project.Path))
            throw new InvalidOperationException("The board is closing or this repository is already registered.");
    }
}
