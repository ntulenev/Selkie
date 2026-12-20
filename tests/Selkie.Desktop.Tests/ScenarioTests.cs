using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class ScenarioTests
{
    [Fact]
    public void QuotesOperandsAndRejectsUnknownActions()
    {
        Assert.Equal(4, BrowserChecks.Parse("exists main\nfill #name|Selkie\nclick #go\ntext Hello").Length);
        Assert.DoesNotContain("\";alert", BrowserChecks.Script("click \";alert(1)"));
        Assert.Throws<ArgumentException>(() => BrowserChecks.Parse("eval code"));
        Assert.Throws<ArgumentException>(() => BrowserChecks.Parse("fill #name"));
    }
}
