using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Codex;
using Xunit;

namespace Selkie.Tests;

public sealed class ModelDiscoveryTests
{
    [Fact]
    public async Task CombinesVisiblePagesAndUsesConfiguredDefaults()
    {
        var input = new StringReader("""
            {"id":1,"result":{}}
            {"id":2,"result":{"data":[{"id":"hidden","hidden":true},{"model":"one","isDefault":true}],"nextCursor":"p"}}
            {"id":3,"result":{"data":[{"model":"two","supportedReasoningEfforts":[{"reasoningEffort":"high"}]}]}}
            {"id":4,"result":{"config":{"model":"two","model_reasoning_effort":"high"}}}
            """);
        var output = new StringWriter();
        var models = await new ModelDiscovery(input, output).RunAsync(CancellationToken.None);
        Assert.Equal(["one", "two"], models.Select(m => m.Id));
        var selected = Assert.Single(models, m => m.IsDefault);
        Assert.Equal("two", selected.Id);
        Assert.Equal("high", selected.DefaultEffort);
        Assert.Contains("cursor", output.ToString());
        Assert.DoesNotContain("thread/start", output.ToString());
    }

    [LiveCodex]
    public async Task ListsModelsForTheLocalLoginWithoutStartingATurn()
    {
        using var logs = new LoggerFactory();
        var agent = new CodexAgent(Options.Create(new CodexOptions()), logs.CreateLogger<CodexAgent>());
        var models = await agent.ListAsync(CancellationToken.None);
        Assert.NotEmpty(models);
        Assert.All(models, m => Assert.False(string.IsNullOrWhiteSpace(m.Id)));
        Assert.Contains(models, m => m.Efforts.Length > 0);
    }
}
