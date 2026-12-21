using Microsoft.Extensions.Logging;
using Selkie.Abstractions;
using Selkie.Core;

namespace Selkie;

internal static class TestBoard
{
    internal static Board Create(IBoardStore store, ICodingAgent agent, ILogger<Board> logger,
        IRepositoryProbe repositories, IGitWorkspace git, IVerifier verifier, IEnvironmentProbe? probe = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        var responses = new Codex.AgentResponses();
        var execution = new AttemptExecution(store, agent, verifier, git, repositories, responses, probe);
        return new Board(store, agent, logger, repositories, git, new AutomaticDelivery(git, verifier),
            execution, responses, probe);
    }
}
