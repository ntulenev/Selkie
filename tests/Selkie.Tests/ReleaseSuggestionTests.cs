using Selkie.Models.Projects;
using Xunit;

namespace Selkie.Tests;

public sealed class ReleaseSuggestionTests
{
    [Theory]
    [InlineData("123 Ship it!", ReleaseBump.Patch)]
    [InlineData("123 Ship it!: release", ReleaseBump.Patch)]
    [InlineData("123 feat!: remove old API", ReleaseBump.Major)]
    [InlineData("123 fix: correct export", ReleaseBump.Patch)]
    [InlineData("123 feat(ui): inspect HTTP", ReleaseBump.Minor)]
    [InlineData("123 Merge feature/inspector", ReleaseBump.Minor)]
    [InlineData("123 feat: update\n456 refactor(api)!: remove support", ReleaseBump.Major)]
    public void RanksBreakingChangesAboveFeatures(string log, ReleaseBump expected)
    {
        var release = new ReleasePlan(ProjectId.New(), "main", "abc", "", "v1.0.0", log);
        Assert.Equal(expected, release.Suggest());
    }
}
