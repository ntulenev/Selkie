using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

internal sealed class FakeAgent : ICodingAgent
{
    public Task<string> ExecuteAsync(Attempt attempt, CancellationToken token) => Run(attempt, token);
    public Func<Attempt, CancellationToken, Task<string>> Run { get; set; } = null!;
}
