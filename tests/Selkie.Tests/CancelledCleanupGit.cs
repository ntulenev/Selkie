using System.Reflection;
using Selkie.Abstractions;

namespace Selkie.Tests;

public class CancelledCleanupGit : DispatchProxy
{
    protected override object Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name != nameof(IGitWorkspace.GitAsync)) throw new NotSupportedException();
        var action = (GitAction)args![2]!;
        if (action == FailOn) throw new IOException("Git failed");
        if (action == GitAction.Cleanup)
        {
            Stop.Cancel();
            throw new OperationCanceledException("Cleanup cancelled", Stop.Token);
        }
        var pending = new GitFile("src/App.cs", "M", "patch", true);
        var before = new GitReview("dir", "feature", "main", "aaaa", "aaaa", "diff") { Files = [pending] };
        var commit = before with { Commit = "bbbb", Files = [pending with { Pending = false }] };
        if (action == GitAction.Commit) return Task.FromResult(commit);
        if (action == GitAction.Merge) _merged = true;
        return Task.FromResult(_merged ? commit with { CanCleanup = true, TargetCommit = "bbbb" } : before);
    }

    public GitAction? FailOn { get; set; }
    public CancellationTokenSource Stop { get; set; } = null!;
    private bool _merged;
}
