using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.App.Hosting;
using Selkie.Persistence;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class DesktopLifetimeTests : IDisposable
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpensOnlyAfterPendingArchiveIsResolved(bool valid)
    {
        var path = Path.Combine(_root.FullName, "board.db");
        var settings = Path.ChangeExtension(path, "workspace.json");
        var services = Composition.Build(path);
        await using var lifetime = new DesktopLifetime(services);
        var archive = services.GetRequiredService<IWorkspaceArchive>();
        var pending = path + ".restore.zip";
        if (valid)
        {
            _ = new SqliteStore(Options.Create(new StorageOptions { FilePath = path }));
            File.WriteAllText(settings, System.Text.Json.JsonSerializer.Serialize(new WorkspaceData { Light = true }));
            var backup = Path.Combine(_root.FullName, "source.zip");
            archive.Backup(backup);
            Assert.True(archive.Stage(backup, _ => true));
        }
        else File.WriteAllText(pending, "invalid archive");
        File.WriteAllText(settings, "{}");
        var stages = new List<string>();
        var warnings = new List<string>();
        var library = await lifetime.OpenAsync((operation, label) =>
        {
            stages.Add(label);
            return operation;
        }, warnings.Add);
        Assert.Equal(["Restoring workspace…", "Opening workspace…"], stages);
        Assert.Equal(valid, library.Data.Light);
        Assert.False(archive.Pending);
        if (valid) Assert.Empty(warnings);
        else
        {
            Assert.Single(warnings);
            Assert.Single(_root.GetFiles("*.failed"));
        }
        await lifetime.MaintainAsync(new WorkspaceData());
        await lifetime.MaintainAsync(new WorkspaceData { BackupCount = 1, RetentionDays = 1 });
        Assert.Single(_root.GetFiles("*.zip", SearchOption.AllDirectories)
            .Where(file => file.Directory!.Name == "Daily"));
    }

    [Fact]
    public async Task UnrecoverableRollbackStopsStartupBeforeOpeningBoard()
    {
        var path = Path.Combine(_root.FullName, "board.db");
        File.WriteAllText(path + ".restore.zip", "pending");
        File.WriteAllText(path + ".restore.zip.rollback", "damaged");
        await using var lifetime = new DesktopLifetime(Composition.Build(path));
        var warnings = new List<string>();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            lifetime.OpenAsync((operation, _) => operation, warnings.Add));
        Assert.Empty(warnings);
        Assert.False(File.Exists(path));
        Assert.True(File.Exists(path + ".restore.zip.rollback"));
    }

    [Fact]
    public async Task ExitDrainsOneMaintenancePassEvenAfterBackupFailure()
    {
        var services = new ServiceCollection();
        var retention = new SlowRetention();
        var options = Options.Create(new StorageOptions { FilePath = Path.Combine(_root.FullName, "test.db") });
        services.AddSingleton<IDiagnosticJournal>(_ => new DiagnosticJournal(options));
        services.AddSingleton<ILogRetention>(retention);
        services.AddSingleton<IWorkspaceArchive>(_ => throw new IOException("Backup unavailable"));
        var provider = services.BuildServiceProvider();
        var lifetime = new DesktopLifetime(provider);
        var settings = new WorkspaceData { BackupCount = 1, RetentionDays = 7 };
        var first = lifetime.MaintainAsync(settings);
        await retention.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            Assert.Same(first, lifetime.MaintainAsync(settings));
            var shutdown = lifetime.DisposeAsync().AsTask();
            Assert.False(shutdown.IsCompleted);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => lifetime.MaintainAsync(settings));
            retention.Release.Set();
            await shutdown;
            Assert.True(first.IsCompletedSuccessfully);
            Assert.Throws<ObjectDisposedException>(() => provider.GetRequiredService<ILogRetention>());
        }
        finally { retention.Release.Set(); }
    }

    public void Dispose() => _root.Delete(true);

    private sealed class SlowRetention : ILogRetention
    {
        public int Prune(DateTime before)
        {
            Started.SetResult();
            Release.Wait(TimeSpan.FromSeconds(15));
            throw new IOException("Store unavailable");
        }

        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ManualResetEventSlim Release { get; } = new();
    }

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
}
