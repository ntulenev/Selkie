using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Uses ordinary board tasks for long-lived coding sessions and reviewed local file actions.
/// </summary>
public sealed partial class BoardViewModel
{
    /// <summary>
    /// Starts a new coding thread or continues the selected review using the same project restrictions.
    /// </summary>
    /// <param name="text">
    /// User-authored coding request.
    /// </param>
    /// <param name="follow">
    /// Resume the reviewed agent thread.
    /// </param>
    public async Task CodeAsync(string text, bool follow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (Project is not { } project || Editing) throw new InvalidOperationException("Select a project first.");
        if (follow)
        {
            if (Selected is not { Stage: Stage.Review, ThreadId: not null } review)
                throw new InvalidOperationException("Select a completed conversation in Review.");
            await WriteAsync(() => _board.RequestChanges(review, text));
            Select(review);
            return;
        }
        const int titleLimit = 90;
        var line = text.Trim().Split('\n')[0].Trim();
        var title = line[..Math.Min(titleLimit, line.Length)];
        var card = new WorkItem(project.Id, title).Edit(title, text, Priority.Normal)
            .WithWorkflow(project.Policy.DefaultWorkflow);
        await WriteAsync(() => _board.Save(card));
        Select(card);
        if (Selected?.Stage == Stage.Todo)
        {
            await WriteAsync(() =>
            {
                if (_board.Tasks(project.Id).Any(t => t.Id == card.Id && t.Stage == Stage.Todo))
                    _board.Start(card.Id);
            });
        }
        Refresh();
    }

    /// <summary>
    /// Creates independent alternatives with a shared experiment name and explicit worktree requirements.
    /// </summary>
    /// <param name="goal">
    /// Common behavior all variants must provide.
    /// </param>
    /// <param name="alternatives">
    /// One design direction per line.
    /// </param>
    public async Task ExperimentAsync(string goal, string alternatives)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(goal);
        if (Project is not { UseWorktrees: true } project || project.Policy.AutoMerge || project.Policy.AutoCommit)
            throw new InvalidOperationException("Enable worktrees and disable automatic delivery for experiments.");
        var options = alternatives.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        const int maxVariants = 5;
        const int minimum = 2;
        if (options.Length is < minimum or > maxVariants || options.Any(o => o.Length > VariantLength))
            throw new ArgumentException("Enter two to five distinct variants of up to 80 characters.");
        var route = "Experiment / " + Guid.NewGuid().ToString("N")[..GroupLength];
        var cards = options.Select(option =>
        {
            var title = $"Variant · {option}";
            return new WorkItem(project.Id, title).Edit(title, $"{goal}\n\nDesign direction: {option}\n" +
                "Work only in this checkout. Do not merge or publish. Explain how to compare the result.",
                Priority.Normal).Plan(route);
        }).ToArray();
        await WriteAsync(() => _board.EnqueuePlan(cards, true));
        Select(cards[0]);
    }

    /// <summary>
    /// Selects a task and loads its current transcript.
    /// </summary>
    /// <param name="id">
    /// Session card in this project.
    /// </param>
    public void OpenSession(WorkItemId id) => Select(Roadmap.Single(t => t.Id == id));

    /// <summary>
    /// Performs an operation against a reviewed isolated checkout.
    /// </summary>
    /// <param name="item">
    /// Selected task snapshot.
    /// </param>
    /// <param name="action">
    /// Requested local review operation.
    /// </param>
    /// <param name="expected">
    /// Previously displayed changes.
    /// </param>
    /// <param name="token">
    /// Cancellation for the active workspace.
    /// </param>
    public Task<GitReview> StudioGitAsync(WorkItem item, GitAction action, GitReview? expected, CancellationToken token) =>
        _board.GitAsync(item, action, expected, token);

    private const int VariantLength = 80;
    private const int GroupLength = 8;
}
