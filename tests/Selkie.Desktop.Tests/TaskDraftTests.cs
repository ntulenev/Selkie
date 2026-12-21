using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class TaskDraftTests : IAsyncLifetime
{
    public TaskDraftTests()
    {
        _options = Options.Create(new StorageOptions { FilePath = Path.Combine(_folder.FullName, "board.db") });
        _store = new SqliteStore(_options);
        _project = new Project("Prototype", new RepositoryPath(_folder.FullName));
        _store.Save(_project);
        _board = TestBoard.Create(_store, _desktop, _logs.CreateLogger<Board>(), _desktop,
            new GitWorkspace(), new StackVerifier());
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (_library != null) await _library.DisposeAsync();
        await _board.DisposeAsync();
        _logs.Dispose();
        _folder.Delete(true);
    }

    [Fact]
    public async Task BusyStudioRetriesNeverCreateQueuedSessions()
    {
        _board.Save(_project with { Name = "Harbor API" });
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var screen = new BoardViewModel(_board, _desktop, _desktop, _library, _desktop);
        await screen.CodeAsync("Long running session", false);
        var started = Assert.Single(_store.Tasks());
        Assert.Equal(Stage.InProgress, started.Stage);
        Assert.Equal(started.Id, screen.Selected!.Id);
        for (var retry = 0; retry < 2; retry++)
            await Assert.ThrowsAsync<InvalidOperationException>(() => screen.CodeAsync("Second", false));
        Assert.Equal(started.Id, Assert.Single(_store.Tasks()).Id);
        Assert.Equal(started.Id, Assert.Single(_board.Snapshot()).Id);
        _board.Stop(started.Id);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public async Task RecoversRevocationButNeverGrantsAccess(bool granted, bool requested, bool keep)
    {
        _board.Save(new WorkItem(_project.Id, "Task").WithFullAccess(granted));
        var screen = await OpenAsync("Edit");
        screen.Editor.FullAccess = requested;
        if (keep)
        {
            screen.Editor.Description = "Updated";
            await screen.KeepDraftCommand.ExecuteAsync(null);
        }
        else
        {
            screen.RefreshIfChanged();
            await WaitForAutosaveAsync(screen);
        }

        Assert.Equal(granted, Assert.Single(_store.Tasks()).FullAccess);
        var restored = await OpenAsync("Edit");
        Assert.Equal("Draft restored", restored.Editor.DraftStatus);
        Assert.Equal(granted && requested, restored.Editor.FullAccess);
        await restored.SaveCommand.ExecuteAsync(null);
        Assert.False(restored.Editing);
        Assert.Equal(granted && requested, Assert.Single(_store.Tasks()).FullAccess);
    }

    [Fact]
    public async Task RequiresExplicitRemovalOfMissingLinksAcrossDraftSaves()
    {
        var removed = new WorkItem(_project.Id, "One");
        var retained = new WorkItem(_project.Id, "Two");
        _board.Save(removed);
        _board.Save(retained);
        var screen = await OpenAsync("New");
        screen.Editor.Title = "Dependent";
        foreach (var candidate in screen.Editor.Candidates) candidate.Required = true;
        await screen.KeepDraftCommand.ExecuteAsync(null);
        _board.Delete(removed.Id);

        var restored = await OpenAsync("New");
        Assert.True(restored.Editor.HasMissingPrerequisites);
        restored.Editor.Description = "Updated";
        restored.RefreshIfChanged();
        await WaitForAutosaveAsync(restored);
        var reopened = await OpenAsync("New");
        await reopened.SaveCommand.ExecuteAsync(null);
        Assert.True(reopened.Editing);
        Assert.Contains("missing links", reopened.Editor.Error);
        Assert.Single(_store.Tasks());
        reopened.Editor.RemoveMissingPrerequisitesCommand.Execute(null);
        Assert.False(reopened.Editor.HasMissingPrerequisites);
        Assert.Empty(reopened.Editor.Error);
        await reopened.SaveCommand.ExecuteAsync(null);
        Assert.False(reopened.Editing);
        var saved = _store.Tasks().Single(item => item.Title == "Dependent");
        Assert.Equal(retained.Id, Assert.Single(saved.Dependencies));
        Assert.Equal("Updated", saved.Description);
    }

    private async Task<BoardViewModel> OpenAsync(string mode)
    {
        // Match application shutdown before reopening the same workspace with a new writer.
        if (_library != null) await _library.DisposeAsync();
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var screen = new BoardViewModel(_board, _desktop, _desktop, _library, _desktop);
        if (mode == "Edit") screen.SelectCommand.Execute(Assert.Single(_board.Snapshot()));
        screen.EditCommand.Execute(mode);
        return screen;
    }

    private static async Task WaitForAutosaveAsync(BoardViewModel screen)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (screen.Editor.DraftStatus == "Saving…") await Task.Delay(10, timeout.Token);
        Assert.Equal("Draft saved", screen.Editor.DraftStatus);
    }

    private WorkspaceLibrary? _library;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly LoggerFactory _logs = new();
    private readonly SampleWorkspace _desktop = new();
    private readonly IOptions<StorageOptions> _options;
    private readonly SqliteStore _store;
    private readonly Project _project;
    private readonly Board _board;
}
