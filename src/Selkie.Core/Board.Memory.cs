using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Applies memory edits against current project state and previews exactly the proposed guidance.
/// </summary>
public sealed partial class Board
{
    /// <inheritdoc/>
    public async Task<string> SurveyAsync(Project project, string goal, CancellationToken token)
    {
        if (!_published.Projects.Any(p => p == WithHistory(project, p))) throw new InvalidOperationException("Reopen the project.");
        var paths = await _git.IndexAsync(project.Path, token).ConfigureAwait(false);
        return await Task.Run(() => ProjectSurvey.Describe(project.Path.Value, paths, goal, token), token);
    }

    /// <inheritdoc/>
    public void SaveMemory(MemoryChange change)
    {
        lock (_gate)
        {
            var (project, edits) = PrepareMemory(change);
            if (_closing || _gitBusy.Contains(project.Id))
                throw new InvalidOperationException("Wait for Git to finish or reopen the board.");
            _store.SaveMemory(project, edits.Values);
            _projects[project.Id] = project;
            foreach (var item in edits.Values) _items[item.Id] = item;
            Publish();
        }
    }

    /// <inheritdoc/>
    public Task<string> PreviewMemoryAsync(MemoryChange change, string goal, CancellationToken token)
    {
        Project project;
        WorkItem[] tasks;
        lock (_gate)
        {
            var (updated, edits) = PrepareMemory(change);
            project = updated;
            tasks = Tasks(project.Id).Select(t => edits.GetValueOrDefault(t.Id, t)).ToArray();
        }
        return PreviewDraft();

        async Task<string> PreviewDraft()
        {
            var preview = await PreviewAsync(project, goal, tasks, token);
            var missing = MissingReferences(change);
            return missing.Length == 0 ? preview :
                $"[Local warning · check missing memory paths · {missing}]\n\n{preview}";
        }
    }

    private static string MissingReferences(MemoryChange change)
    {
        const int maxReferences = 100;
        const int maxWarnings = 4;
        var notes = string.Join("\n", change.Knowledge.Decisions.Where(d => d.Retired == null)
            .Select(d => d.Reason).Append(change.Knowledge.Architecture).Append(change.Notes));
        var paths = System.Text.RegularExpressions.Regex.Matches(notes,
                @"`([a-zA-Z0-9_./-]+\.(?:cs|csproj|slnx|xaml|md))`")
            .Select(m => m.Groups[1].Value).Where(p => !Path.IsPathRooted(p) && !p.Split('/').Contains(".."))
            .Distinct().Take(maxReferences);
        return string.Join(", ", paths.Where(p => !File.Exists(Path.Combine(change.Original.Path.Value, p)))
            .Take(maxWarnings));
    }

    private async Task<string> PreviewAsync(Project project, string goal, IReadOnlyList<WorkItem> tasks,
        CancellationToken token)
    {
        var guidance = project.Policy.Standards.Apply(project.Instructions);
        var context = await ContextAsync(project, goal, token, tasks);
        return (guidance + "\n\n" + context).Trim();
    }

    private (Project Project, Dictionary<WorkItemId, WorkItem> Edits) PrepareMemory(MemoryChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var original = change.Original;
        var current = _projects[original.Id];
        if (current.Path != original.Path || current.Policy != WithHistory(original, current).Policy)
            throw new InvalidOperationException("Project settings changed. Reopen project memory before saving.");
        var edits = new Dictionary<WorkItemId, WorkItem>();
        foreach (var (item, text) in change.Summaries)
        {
            if (item.ProjectId != current.Id || !ReferenceEquals(_items.GetValueOrDefault(item.Id), item))
                throw new InvalidOperationException("An edited task changed. Reopen project memory before saving.");
            edits.Add(item.Id, item.Annotate(text));
        }
        var policy = current.Policy with
        {
            Knowledge = change.Knowledge, Memory = change.Notes,
            Standards = current.Policy.Standards with { Stack = change.Stack, Guidelines = change.Guidelines }
        };
        policy.Validate();
        return (current with { Policy = policy }, edits);
    }
}
