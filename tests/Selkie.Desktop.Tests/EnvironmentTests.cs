using Selkie.App.Hosting;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class EnvironmentTests
{
    [Theory]
    [InlineData("fail")]
    [InlineData("cancel")]
    [InlineData("pass")]
    public async Task ReportsEveryCleanupFailureAndPreservesTheOriginalOutcome(string result)
    {
        var stops = new List<string>();
        var evidence = new List<string>();
        var host = new RunSession(new CleanupFailure(stops));
        using var cancel = new CancellationTokenSource();
        var suite = new AcceptanceSuite
        {
            Profiles = [new LaunchProfile { Name = "database" }, new LaunchProfile { Name = "server" }],
            Checks = [],
            Browser = token =>
            {
                if (result == "fail") throw new FormatException("Original cause");
                if (result == "cancel") cancel.Cancel();
                token.ThrowIfCancellationRequested();
                return Task.FromResult((true, "Done"));
            }
        };
        var error = await Record.ExceptionAsync(() => AcceptanceVerifier.Replay("checkout", suite, host,
            (_, text) => evidence.Add(text), () => true, cancel.Token));
        if (result == "fail") Assert.Equal("Original cause", Assert.IsType<FormatException>(error).Message);
        if (result == "cancel")
            Assert.Equal(cancel.Token, Assert.IsType<OperationCanceledException>(error).CancellationToken);
        if (result == "pass") Assert.Equal(2, Assert.IsType<AggregateException>(error).InnerExceptions.Count);
        Assert.Equal(["server", "database"], stops);
        foreach (var name in stops) Assert.Contains(evidence, line => line.Contains("Could not stop " + name));
    }

    [Fact]
    public async Task ReplaysAnApprovedEnvironmentAndStopsItsForegroundProcess()
    {
        if (Environment.GetEnvironmentVariable("SELKIE_BROWSER_TEST") != "1") return;
        var root = System.IO.Directory.CreateTempSubdirectory();
        try
        {
            var port = ServiceGroup.Available(0);
            var url = $"http://127.0.0.1:{port}/";
            System.IO.File.WriteAllText(System.IO.Path.Combine(root.FullName, "index.html"), "currency ready");
            var suite = new AcceptanceSuite
            {
                Profiles = [new LaunchProfile { Url = url, Command = $"python -m http.server {port} --bind 127.0.0.1" }],
                Checks = [new SavedRequest { Address = url, Expect = "currency ready", Name = "Ready" }]
            };
            var evidence = new List<string>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await AcceptanceVerifier.Replay(root.FullName, suite, new RunSession(new LocalRunFactory(new WindowsCredentials())), (_, text) => evidence.Add(text),
                () => true, timeout.Token);
            Assert.Contains("PASS · Ready", evidence);
            using var client = new System.Net.Sockets.TcpClient();
            await Assert.ThrowsAsync<System.Net.Sockets.SocketException>(() => client.ConnectAsync("127.0.0.1", port));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void FailedResponsesCannotPassEvenWhenTheyContainTheExpectedText()
    {
        var spec = new SavedRequest { Expect = "GBP" };
        Assert.False(AcceptanceVerifier.Matches(spec, "HTTP 500\nGBP"));
        Assert.True(AcceptanceVerifier.Matches(spec, "HTTP 200\nGBP"));
        Assert.False(AcceptanceVerifier.Matches(spec with { Method = "MCP call" },
            "{\"isError\":true,\"message\":\"GBP\"}"));
    }

    [Fact]
    public void StartsRequirementsOnceAndRejectsBrokenGroups()
    {
        var api = new LaunchProfile { Name = "api", After = "storage", Grouped = true };
        var storage = new LaunchProfile { Name = "storage", Grouped = true };
        Assert.Equal([storage, api], ServiceGroup.Order([api, storage, new LaunchProfile()]));
        Assert.Throws<ArgumentException>(() => ServiceGroup.Order([api]));
        Assert.Throws<ArgumentException>(() => ServiceGroup.Order([api, storage with { After = "api" }]));
    }
}
