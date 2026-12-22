using Selkie.Codex;
using Xunit;

namespace Selkie.Tests;

public sealed class AgentResponsesTests
{
    [Theory]
    [InlineData("```json\n{bad}\n```")]
    [InlineData("```json\n{}")]
    [InlineData("```text\n{}\n```")]
    [InlineData("```json\n{}\n```\nextra")]
    [InlineData("{\"Testing\":\"A\",\"Testing\":\"B\"}")]
    public void RejectsMalformedOrAmbiguousAssignments(string answer) =>
        Assert.Null(_responses.ReadAssignments(answer));

    [Theory]
    [InlineData("[null]")]
    [InlineData("[]")]
    [InlineData("""[{"title":"Test","dependsOn":null}]""")]
    [InlineData("""[{"title":"Test","dependsOn":["1"]}]""")]
    [InlineData("""[{"title":"Test","title":"Other"}]""")]
    [InlineData("""[{"title":"Test","workflow":null}]""")]
    public void RejectsMalformedSuggestions(string answer) =>
        Assert.Throws<InvalidDataException>(() => _responses.ReadPlan(answer));

    [Fact]
    public void DecodesOrderedTaskSuggestions()
    {
        var rows = _responses.ReadPlan("""
            Here is the plan.
            [{"title":"Fetch"},{"title":"Expose","workflow":"Review","dependsOn":[1]}]
            """);
        Assert.Equal("Fetch", rows[0].Title);
        Assert.Equal("Review", rows[1].Workflow);
        Assert.Equal(1, Assert.Single(rows[1].DependsOn));
    }

    [Theory]
    [InlineData("""{"passed":"true","summary":"OK"}""")]
    [InlineData("""{"passed":true,"summary":"OK","extra":false}""")]
    [InlineData("""{"passed":true,"summary":" "}""")]
    [InlineData("""{"passed":false,"passed":true,"summary":"OK"}""")]
    [InlineData("No verdict")]
    public void RejectsAmbiguousReviews(string answer) => Assert.Null(_responses.ReadVerdict(answer));

    [Fact]
    public void PreservesNegativeVerdicts()
    {
        var result = _responses.ReadVerdict("""{"passed":false,"summary":"Check failed"}""");
        Assert.NotNull(result);
        Assert.False(result.Passed);
        Assert.Equal("Check failed", result.Summary);
    }

    private readonly AgentResponses _responses = new();
}
