using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Holds the board's Git reservation while operating on a reviewed project revision.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public async Task<string> RepositoryAsync(Project project, RepositoryRequest request, CancellationToken token)
    {
        var id = project.Id;
        lock (_gate)
        {
            if (_closing || _projects[id] != project || _active.Keys.Any(key => _items[key].ProjectId == id))
                throw new InvalidOperationException("Finish active work and reopen the current project.");
            if (request.Operation is not (RepositoryOperation.Points or RepositoryOperation.Compare) &&
                (_running && !project.QueuePaused ||
                 request.Operation != RepositoryOperation.Integrate &&
                 _items.Values.Any(t => t.ProjectId == id && t.Stage == Stage.Review)))
                throw new InvalidOperationException("Pause scheduling and finish pending reviews first.");
            if (request.Operation == RepositoryOperation.RevertTask)
            {
                if (request.Card is not { Isolated: true, Stage: Stage.Done } card || card.ProjectId != id ||
                    !_items.TryGetValue(card.Id, out var saved) || saved != card ||
                    _items.Values.Any(t => t.Dependencies.Contains(card.Id)))
                    throw new InvalidOperationException("Select an accepted isolated task without dependent cards.");
            }
            if (!_gitBusy.Add(id)) throw new InvalidOperationException("Git is busy.");
        }
        try
        {
            var result = await _git.RepositoryAsync(project, request, token).ConfigureAwait(false);
            if (request.Operation == RepositoryOperation.Integrate)
            {
                var combined = project with { Path = new RepositoryPath(result) };
                try
                {
                    var report = await _execution.VerifyReleaseAsync(combined, token).ConfigureAwait(false);
                    return $"Integrated in a separate checkout · {result}\n{report}";
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    return $"Verification failed in {result}\n{ex.GetBaseException().Message}";
                }
            }
            if (request.Operation != RepositoryOperation.VerifyRelease) return result;
            var checks = await _execution.VerifyReleaseAsync(project, token).ConfigureAwait(false);
            await _git.RepositoryAsync(project, request, token).ConfigureAwait(false);
            return checks;
        }
        finally
        {
            lock (_gate)
            {
                _gitBusy.Remove(id);
                Dispatch();
            }
        }
    }
}
