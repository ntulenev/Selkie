using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Xunit;

namespace Selkie.Tests;

public sealed class IdleTests : IExecutionSession, IVerifier
{
    [Fact]
    public async Task ChecksSuspendIdleMonitoringAndAdvisoryProgressRestartsIt()
    {
        var project = new Project("Local", new RepositoryPath(Path.GetTempPath()))
        {
            VerifyBuild = true, ReviewWithCodex = true, Policy = new ExecutionPolicy { IdleLimit = 1 }
        };
        var task = new WorkItem(project.Id, "Verify").Start();
        var attempt = new Attempt(project, task, _ => { }, (_, _) => { }, (_, _) => throw new InvalidOperationException())
        {
            Progress = (_, _, _) => throw new InvalidOperationException("Advisory usage must remain separate.")
        };
        var agent = new FakeAgent
        {
            Run = (turn, _) =>
            {
                if (!turn.AnalysisOnly) return Task.FromResult("Built");
                Assert.Equal(1, _option);
                turn.Log("Reviewer", "Reading");
                turn.Progress!("Reviewer", "Inspecting", new EventContext
                {
                    ThreadId = "review", TurnId = "turn", Total = new TokenCounts { Total = 1 }
                });
                return Task.FromResult("Verified");
            }
        };
        var runner = new WorkflowRunner(agent, this, attempt, this, new AgentResponses());
        Assert.Equal("Built", await runner.ExecuteAsync(default));
        Assert.True(_verified);
        Assert.Equal(2, _activity);
    }

    [Fact]
    public async Task ExpirationAndExplicitStopHaveDifferentReasons()
    {
        using var session = new Session();
        session.Watch(TimeSpan.Zero);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Task.Delay(Timeout.Infinite, session.Token).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(session.IdleExpired);
        using var stopped = new Session();
        stopped.Watch(1);
        stopped.Cancel();
        Assert.False(stopped.IdleExpired);
        var task = new WorkItem(ProjectId.New(), "Stopped").Start();
        var result = AttemptCompletion.Decide(task, DeliveryOutcome.Review, null, null, true, false, session.IdleExpired);
        Assert.Contains("idle limit", result.Card.Reason);
    }

    Task ICheckProvider.VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        Assert.Equal(0, _option);
        _verified = true;
        return Task.CompletedTask;
    }

    void IExecutionSession.Touch() => _activity++;
    void IExecutionSession.Watch(int option) => _option = option;
    public bool Resume => false;
    public bool Waiting => false;
    public string? LastMessage => null;

    private int _option = 1;
    private int _activity;
    private bool _verified;
}
