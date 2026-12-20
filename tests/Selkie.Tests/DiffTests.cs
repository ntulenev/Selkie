using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Tests;

public sealed class DiffTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void NormalizesLineEndingsBeforeLabelingCode(string newline)
    {
        var patch = string.Join(newline, "@@ -1 +1 @@", "-old", "+new", "");
        Assert.Equal(new DiffRow(1, "old", 1, "new", true), DiffRow.Parse(patch).Last());
    }

    [Fact]
    public void AlignsUnequalRunsAndResetsCoordinatesAtHunks()
    {
        var lines = DiffRow.Parse("""
            --- a/code.cs
            +++ b/code.cs
            @@ -3,2 +3,3 @@
             context
            -before
            +after
            +extra
            @@ -30 +31,0 @@
            -gone
            """);
        Assert.Equal(new DiffRow(4, "before", 4, "after", true), lines[2]);
        Assert.Equal(new DiffRow(null, "", 5, "extra", true), lines[3]);
        Assert.Equal(new DiffRow(30, "gone", null, "", true), lines.Last());
        Assert.Contains("Binary", DiffRow.Parse("GIT binary patch")[0].Before);
    }
}
