using Selkie.Abstractions;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Routes pending parent edges through topologically ordered commits without moving unrelated branches.
/// </summary>
public sealed class CommitGraph
{
    /// <summary>
    /// Assigns a stable column to each pending parent until that commit appears.
    /// </summary>
    /// <param name="commits">
    /// Git history ordered with children before their parents.
    /// </param>
    public static CommitRow[] Layout(IEnumerable<GitCommit> commits) => new CommitGraph().Append(commits);

    /// <summary>
    /// Continues the current lanes with the next page, returning only newly laid out rows.
    /// </summary>
    /// <param name="commits">
    /// The next consecutive commits in child-before-parent order.
    /// </param>
    public CommitRow[] Append(IEnumerable<GitCommit> commits)
    {
        ArgumentNullException.ThrowIfNull(commits);
        var lanes = _lanes;
        var result = new List<CommitRow>();
        foreach (var commit in commits)
        {
            var lane = lanes.IndexOf(commit.Id);
            var incoming = lane >= 0;
            if (!incoming) lane = Reserve(lanes);
            lanes[lane] = null;
            var through = Enumerable.Range(0, lanes.Count).Where(i => lanes[i] != null).ToArray();
            var outgoing = new List<int>();
            foreach (var parent in commit.Parents)
            {
                var column = lanes.IndexOf(parent);
                if (column < 0)
                {
                    column = outgoing.Count == 0 ? lane : Reserve(lanes);
                    lanes[column] = parent;
                }
                outgoing.Add(column);
            }
            result.Add(new CommitRow
            {
                Commit = commit, Lane = lane, Through = through, Incoming = incoming, Outgoing = [.. outgoing]
            });
        }
        return [.. result];
    }

    private static int Reserve(List<string?> lanes)
    {
        var free = lanes.IndexOf(null);
        if (free >= 0) return free;
        lanes.Add(null);
        return lanes.Count - 1;
    }

    internal int Width => _lanes.Count;
    private readonly List<string?> _lanes = [];
}
