using Selkie.Presentation.ViewModels;
using Selkie.Models.Board;
using System.IO;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class BoardResponsivenessTests
{
    [Fact]
    public async Task CanStopWhileExecutionOutputWaitsForDisk()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            var store = DispatchProxy.Create<IBoardStore, SlowStore>();
            var delay = (SlowStore)store;
            delay.Inner = new SqliteStore(options);
            delay.PauseOnSource = "Output";
            var project = new Project("Probe", new RepositoryPath(folder.FullName));
            var item = new WorkItem(project.Id, SampleWorkspace.Migration);
            delay.Inner.Save(project);
            delay.Inner.Save([item]);
            using var logs = new LoggerFactory();
            var desktop = new SampleWorkspace();
            await using var board = TestBoard.Create(store, desktop, logs.CreateLogger<Board>(), desktop,
                new GitWorkspace(), new StackVerifier());
            board.Start(item.Id);
            try
            {
                await delay.Inside.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await Task.Run(() => board.Stop(item.Id)).WaitAsync(TimeSpan.FromSeconds(3));
            }
            finally { delay.Release.Set(); }
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task PublishesManualMergeAndDependentLaunchTogether()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            var store = DispatchProxy.Create<IBoardStore, SlowStore>();
            var delay = (SlowStore)store;
            delay.Inner = new SqliteStore(options);
            delay.PauseOnWrite = 2;
            var project = new Project("Probe", new RepositoryPath(folder.FullName));
            var first = new WorkItem(project.Id, "A").Start(isolated: true).Complete("done");
            var next = new WorkItem(project.Id, "B").WithDependencies([first.Id]);
            delay.Inner.Save(project);
            delay.Inner.Save([first, next]);
            using var logs = new LoggerFactory();
            var desktop = new SampleWorkspace();
            var git = DispatchProxy.Create<IGitWorkspace, MergedWorkspace>();
            await using var board = TestBoard.Create(store, desktop, logs.CreateLogger<Board>(), desktop, git, new StackVerifier());
            board.Schedule(true);
            var active = board.Snapshot().Single(t => t.Id == first.Id);
            var accept = Task.Run(() => board.GitAsync(active, GitAction.MergeAndAccept, MergedWorkspace.Review, CancellationToken.None));
            try
            {
                await delay.Inside.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var snapshot = board.Snapshot();
                Assert.Equal(Stage.Review, snapshot.Single(t => t.Id == first.Id).Stage);
                Assert.Equal(Stage.Todo, snapshot.Single(t => t.Id == next.Id).Stage);
            }
            finally { delay.Release.Set(); }
            await accept;
            Assert.NotEqual(Stage.Todo, board.Snapshot().Single(t => t.Id == next.Id).Stage);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task SettingsPreserveConcurrentPause()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            var store = new SqliteStore(options);
            var project = new Project("Original", new RepositoryPath(folder.FullName));
            store.Save(project);
            library.Data.LastProject = project.Id;
            using var logs = new LoggerFactory();
            var desktop = new SampleWorkspace();
            await using var board = TestBoard.Create(store, desktop, logs.CreateLogger<Board>(), desktop, new GitWorkspace(), new StackVerifier());
            var screen = new Selkie.Presentation.ViewModels.BoardViewModel(board, desktop, desktop, library, desktop);
            screen.EditCommand.Execute(EditorMode.Settings);
            screen.Editor.Title = "Renamed";
            board.SetQueuePaused(project.Id, true);
            board.Schedule(true);
            var item = new WorkItem(project.Id, "Queued");
            board.Save(item);
            screen.RefreshIfChanged();
            Assert.True(Assert.Single(board.Projects()).QueuePaused);
            Assert.Equal(Stage.Todo, Assert.Single(board.Snapshot()).Stage);
            await screen.SaveCommand.ExecuteAsync(null);
            Assert.Equal("Renamed", Assert.Single(board.Projects()).Name);
            Assert.True(Assert.Single(board.Projects()).QueuePaused);
            Assert.Equal(Stage.Todo, Assert.Single(board.Snapshot()).Stage);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task PublishesAcceptanceAndDependentLaunchTogether()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            var store = DispatchProxy.Create<IBoardStore, SlowStore>();
            var delay = (SlowStore)store;
            delay.Inner = new SqliteStore(options);
            delay.PauseOnWrite = 2;
            var project = new Project("Prototype", new RepositoryPath(folder.FullName));
            var first = new WorkItem(project.Id, "One").Start().Complete("Ready");
            var second = new WorkItem(project.Id, "Two").WithDependencies([first.Id]);
            delay.Inner.Save(project);
            delay.Inner.Save([first, second]);
            using var logs = new LoggerFactory();
            var desktop = new SampleWorkspace();
            await using var board = TestBoard.Create(store, desktop, logs.CreateLogger<Board>(), desktop,
                new GitWorkspace(), new StackVerifier());
            board.Schedule(true);
            var accept = Task.Run(() => board.Accept(first.Id));
            try
            {
                await delay.Inside.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var before = board.Snapshot();
                Assert.Equal(Stage.Review, before.Single(item => item.Id == first.Id).Stage);
                Assert.Equal(Stage.Todo, before.Single(item => item.Id == second.Id).Stage);
            }
            finally { delay.Release.Set(); }
            await accept;
            var after = board.Snapshot();
            Assert.Equal(Stage.Done, after.Single(item => item.Id == first.Id).Stage);
            Assert.NotEqual(Stage.Todo, after.Single(item => item.Id == second.Id).Stage);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task ReadsLastCommittedBoardDuringWrite()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            var store = DispatchProxy.Create<IBoardStore, SlowStore>();
            var delay = (SlowStore)store;
            delay.Inner = new SqliteStore(options);
            var project = new Project("Backup", new RepositoryPath(folder.FullName));
            using var logs = new LoggerFactory();
            var desktop = new SampleWorkspace();
            await using var board = TestBoard.Create(store, desktop, logs.CreateLogger<Board>(), desktop,
                new GitWorkspace(), new StackVerifier());
            var write = Task.Run(() => board.Save(project));
            await delay.Inside.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var read = Task.Run(() => { reading.TrySetResult(); return board.Revision; });
            try
            {
                await reading.Task;
                Assert.Equal(0, await read.WaitAsync(TimeSpan.FromSeconds(2)));
                Assert.Empty(board.Projects());
                Assert.Empty(board.Snapshot());
            }
            finally { delay.Release.Set(); }
            await write;
            Assert.Equal(1, board.Revision);
            Assert.Equal(project.Id, Assert.Single(board.Projects()).Id);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task PersistsNewestQueuedSnapshotWithoutSharingMutableData()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            var id = ProjectId.New();
            var saves = new List<Task>();
            for (var index = 0; index < 100; index++)
            {
                library.Data.Scenarios[id] = index.ToString();
                saves.Add(library.SaveAsync());
            }
            library.Data.Scenarios.Clear();
            await Task.WhenAll(saves);
            var recovered = new WorkspaceLibrary(options, new AttachmentStore(options));
            Assert.Equal("99", recovered.Data.Scenarios[id]);
            Assert.Empty(folder.GetFiles("*.tmp"));
        }
        finally { folder.Delete(true); }
    }
}
