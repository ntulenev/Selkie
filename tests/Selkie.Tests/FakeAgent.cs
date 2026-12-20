using Selkie.Abstractions;

namespace Selkie.Tests;

internal sealed class FakeAgent : ICodingAgent
{
    public Task<string> ExecuteAsync(Attempt attempt, CancellationToken token) => Run(attempt, token);
    public Func<Attempt, CancellationToken, Task<string>> Run { get; set; } = null!;
}
