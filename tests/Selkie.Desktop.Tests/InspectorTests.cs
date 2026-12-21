using System.IO;
using Selkie.App.Hosting;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class InspectorTests
{
    [Theory]
    [InlineData("https://example.com/api")]
    [InlineData("http://user:pass@localhost:5000")]
    [InlineData("file:///C:/test")]
    public async Task RejectsNonLocalRequests(string address)
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            LocalInspector.SendAsync(new SavedRequest { Address = address }, "", default));
    }

    [Fact]
    public void ReadsMatchingEventAndRejectsMismatchedResults()
    {
        var events = "data: {\"id\":1,\"result\":{}}\r\n\r\ndata: {\"id\":2,\"result\":42}\n\n";
        Assert.Equal(42, LocalInspector.Decode(events, true, 2).GetInt32());
        Assert.Throws<InvalidDataException>(() => LocalInspector.Decode(events, true, 3));
        Assert.Throws<InvalidOperationException>(() =>
            LocalInspector.Decode("{\"id\":1,\"error\":\"missing\"}", false, 1));
    }
}
