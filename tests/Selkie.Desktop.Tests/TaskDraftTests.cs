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
        await _board.DisposeAsync();
        _logs.Dispose();
        _folder.Delete(true);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public async Task RecoversRevocationButNeverGrantsAccess(bool granted, bool requested, bool keep)
    {
        _board.Save(new WorkItem(_project.Id, "Task").WithFullAccess(granted));
        var screen = Open("Edit");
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
        var restored = Open("Edit");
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
        var screen = Open("New");
        screen.Editor.Title = "Dependent";
        foreach (var candidate in screen.Editor.Candidates) candidate.Required = true;
        await screen.KeepDraftCommand.ExecuteAsync(null);
        _board.Delete(removed.Id);

        var restored = Open("New");
        Assert.True(restored.Editor.HasMissingPrerequisites);
        restored.Editor.Description = "Updated";
        restored.RefreshIfChanged();
        await WaitForAutosaveAsync(restored);
        var reopened = Open("New");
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

    private BoardViewModel Open(string mode)
    {
        var library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        library.Data.LastProject = _project.Id;
        var screen = new BoardViewModel(_board, _desktop, _desktop, library, _desktop);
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

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly LoggerFactory _logs = new();
    private readonly SampleWorkspace _desktop = new();
    private readonly IOptions<StorageOptions> _options;
    private readonly SqliteStore _store;
    private readonly Project _project;
    private readonly Board _board;
}
