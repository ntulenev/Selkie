using System.IO;
using Microsoft.Extensions.Logging;
using Selkie.App.Hosting;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class DesktopUpdateTests : IUpdateFeed
{
    [Theory]
    [InlineData(false, false, false, "packaged Windows app")]
    [InlineData(true, true, false, "next launch")]
    [InlineData(true, false, false, "up to date")]
    [InlineData(true, false, true, "reopen")]
    public async Task ChecksInstallationAndOnlyDownloadsNewReleases(
        bool installed, bool pending, bool available, string notice)
    {
        IsInstalled = installed;
        PendingRestart = pending;
        _check.SetResult(available);
        using var logs = new LoggerFactory();
        using var updates = new DesktopUpdates(logs.CreateLogger<DesktopUpdates>(), this, _notices.Add);
        await updates.CheckAsync(true);
        Assert.Contains(notice, Assert.Single(_notices));
        Assert.Equal(installed && !pending ? 1 : 0, _checks);
        Assert.Equal(available ? 1 : 0, _downloads);
    }

    [Fact]
    public async Task CoalescesChecksAndCancelsBeforeDownloadOnShutdown()
    {
        using var logs = new LoggerFactory();
        var updates = new DesktopUpdates(logs.CreateLogger<DesktopUpdates>(), this, _notices.Add);
        var pending = updates.CheckAsync(true);
        await updates.CheckAsync(false);
        updates.Dispose();
        _check.SetResult(true);
        await pending;
        await updates.CheckAsync(true);
        Assert.Empty(_notices);
        Assert.Equal(1, _checks);
        Assert.Equal(0, _downloads);
    }

    [Fact]
    public async Task FailedBackgroundCheckStaysSilentAndCanBeRetriedInteractively()
    {
        _check.SetException(new IOException("Offline"));
        using var logs = new LoggerFactory();
        using var updates = new DesktopUpdates(logs.CreateLogger<DesktopUpdates>(), this, _notices.Add);
        await updates.CheckAsync(false);
        Assert.Empty(_notices);
        await updates.CheckAsync(true);
        Assert.Contains("Offline", Assert.Single(_notices));
        Assert.Equal(2, _checks);
    }

    Task<bool> IUpdateFeed.CheckAsync()
    {
        _checks++;
        return _check.Task;
    }

    Task IUpdateFeed.DownloadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _downloads++;
        return Task.CompletedTask;
    }

    public bool IsInstalled { get; private set; } = true;
    public bool PendingRestart { get; private set; }
    private readonly List<string> _notices = [];
    private readonly TaskCompletionSource<bool> _check = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _checks;
    private int _downloads;
}
