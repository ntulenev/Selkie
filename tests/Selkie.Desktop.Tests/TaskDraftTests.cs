using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation;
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
    public async Task EmptyBoardAndClosedEditorsIgnoreUnavailableCommands()
    {
        var screen = await OpenAsync(EditorMode.New);
        await screen.DiscardTaskDraftCommand.ExecuteAsync(null);
        await screen.KeepDraftCommand.ExecuteAsync(null);
        await screen.DiscardTaskDraftCommand.ExecuteAsync(null);
        screen.Project = null;
        Assert.Empty(screen.Roadmap);
        await screen.ToggleProjectCommand.ExecuteAsync(null);
        screen.OpenPlanCommand.Execute(null);
        await screen.GenerateCommand.ExecuteAsync(null);
        await screen.AddPlanCommand.ExecuteAsync(null);
        Assert.False(screen.Planning);
        Assert.Empty(screen.Proposal);
        Assert.Empty(_store.Tasks());
    }

    [Fact]
    public async Task ProjectActionsRespectAnOpenDraftAndIgnoreStaleAlerts()
    {
        var first = new WorkItem(_project.Id, "One");
        var second = new WorkItem(_project.Id, "Two");
        _board.EnqueuePlan([first, second]);
        var screen = await OpenAsync(EditorMode.New);
        var alert = new TaskAlert(_project, first);
        var before = screen.Selected;
        screen.OpenAlert(alert);
        Assert.Same(before, screen.Selected);
        screen.Available = false;
        screen.RefreshIfChanged();
        await screen.KeepDraftCommand.ExecuteAsync(null);
        await screen.DiscardTaskDraftCommand.ExecuteAsync(null);
        Assert.True(screen.Editing);
        screen.Available = true;
        await screen.DiscardTaskDraftCommand.ExecuteAsync(null);
        screen.OpenPlanCommand.Execute(null);
        screen.OpenAlert(alert);
        Assert.Same(before, screen.Selected);
        screen.ClosePlanCommand.Execute(null);
        screen.OpenAlert(new TaskAlert(new Project("Missing", _project.Path), first));
        screen.OpenAlert(new TaskAlert(_project, new WorkItem(_project.Id, "Gone")));
        Assert.Same(before, screen.Selected);
        await screen.ToggleProjectCommand.ExecuteAsync(null);
        Assert.True(_board.Projects().Single().QueuePaused);
        await screen.DropCardAsync(second, first);
        Assert.Equal(second.Id, _board.Tasks(_project.Id).First().Id);
        screen.OpenAlert(alert);
        Assert.Equal(first.Id, screen.Selected!.Id);
    }

    [Fact]
    public async Task AddPlanRetriesAfterValidationErrorWithoutStartingWork()
    {
        var screen = await OpenAsync(EditorMode.New);
        await screen.DiscardTaskDraftCommand.ExecuteAsync(null);
        screen.OpenPlanCommand.Execute(null);
        screen.Goal = " ";
        await screen.GenerateCommand.ExecuteAsync(null);
        Assert.Empty(screen.Proposal);
        Assert.NotEmpty(screen.PlanStatus);
        screen.Goal = "Implement cached exchange rates";
        await screen.GenerateCommand.ExecuteAsync(null);
        Assert.Equal(2, screen.Proposal.Length);
        await screen.AddPlanCommand.ExecuteAsync(null);
        Assert.False(screen.Planning);
        Assert.All(_store.Tasks(), task => Assert.Equal(Stage.Todo, task.Stage));
        Assert.Equal(2, _store.Tasks().Count);
    }

    [Fact]
    public async Task LegacyDraftRequiresReviewAndCanBeDiscardedWithoutChangingTheTask()
    {
        _board.Save(new WorkItem(_project.Id, "Original"));
        var screen = await OpenAsync(EditorMode.Edit);
        screen.Editor.Title = "Legacy";
        await screen.KeepDraftCommand.ExecuteAsync(null);
        var drafts = _library!.Data.Drafts;
        var key = drafts.Keys.Single();
        drafts[key] = drafts[key] with { OriginalVersion = null };
        await _library.SaveAsync();
        var restored = await OpenAsync(EditorMode.Edit);
        Assert.True(restored.Editor.HasDraftConflict);
        Assert.Contains("Original", restored.Editor.CurrentTaskSummary);
        Assert.Equal("Legacy", restored.Editor.Title);
        await restored.DiscardTaskDraftCommand.ExecuteAsync(null);
        var current = await OpenAsync(EditorMode.Edit);
        Assert.False(current.Editor.HasDraftConflict);
        Assert.Equal("Original", current.Editor.Title);
    }

    [Fact]
    public async Task ReopenedConflictRequiresExplicitReplacement()
    {
        _board.Save(new WorkItem(_project.Id, "Initial"));
        var screen = await OpenAsync(EditorMode.Edit);
        var original = _board.Snapshot().Single();
        screen.Editor.Description = "My draft";
        _board.EditTask(original, original.Edit("Current title", "Changed elsewhere", Priority.High));
        await screen.SaveCommand.ExecuteAsync(null);
        Assert.Contains("changed or was deleted", screen.Editor.Error);
        await screen.KeepDraftCommand.ExecuteAsync(null);
        var restored = await OpenAsync(EditorMode.Edit);
        Assert.Equal("Draft restored", restored.Editor.DraftStatus);
        await restored.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Current title", _store.Tasks().Single().Title);
        Assert.True(restored.Editor.HasDraftConflict);
        Assert.Contains("Review the current task", restored.Editor.Error);
        restored.Editor.ConfirmReplacement = true;
        await restored.KeepDraftCommand.ExecuteAsync(null);
        var reopened = await OpenAsync(EditorMode.Edit);
        Assert.True(reopened.Editor.HasDraftConflict);
        Assert.False(reopened.Editor.ConfirmReplacement);
        reopened.Editor.ConfirmReplacement = true;
        await reopened.SaveCommand.ExecuteAsync(null);
        Assert.Equal("My draft", _store.Tasks().Single().Description);
    }

    [Fact]
    public async Task KeptDraftCannotUndoNewerPlanningChanges()
    {
        _board.Save(new WorkItem(_project.Id, "Initial"));
        var screen = await OpenAsync(EditorMode.Edit);
        screen.Editor.Description = "My draft";
        await screen.KeepDraftCommand.ExecuteAsync(null);
        _board.PlanTasks([_board.Snapshot().Single()], "Backend", Priority.High);
        Assert.Equal(Priority.High, _store.Tasks().Single().Priority);
        var restored = await OpenAsync(EditorMode.Edit);
        await restored.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Priority.High, _store.Tasks().Single().Priority);
    }

    [Fact]
    public async Task FailedCloseCanRetryImmediately()
    {
        var attempts = 0;
        var autosave = new DraftAutosave(
            () => ++attempts == 1 ? Task.FromException(new IOException("Busy")) : Task.CompletedTask, _ => { });
        await Assert.ThrowsAsync<IOException>(autosave.FlushAsync);
        await autosave.FlushAsync();
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task AutosaveRetriesAfterAWriteFailureWithoutFurtherTyping()
    {
        var card = new WorkItem(_project.Id, "One").Start().Complete("Ready");
        _store.Save([card]);
        await using var reloaded = TestBoard.Create(_store, _desktop, _logs.CreateLogger<Board>(), _desktop,
            new GitWorkspace(), new StackVerifier());
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var vm = new BoardViewModel(reloaded, _desktop, _desktop, _library, _desktop);
        vm.SelectCommand.Execute(card);
        await vm.FlushDraftAsync();
        var config = Path.ChangeExtension(_options.Value.FilePath, ".workspace.json");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using (File.Open(config, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            vm.Feedback = "Keep this review";
            vm.RefreshIfChanged();
            while (!vm.DraftSaveFailed) await Task.Delay(20, timeout.Token);
        }
        while (vm.DraftSaveFailed)
        {
            vm.RefreshIfChanged();
            await Task.Delay(25, timeout.Token);
        }
        var disk = WorkspaceLibrary.ReadValidated(config);
        Assert.Equal("Keep this review", disk.ReviewDrafts[card.Id.Value].Text);
    }

    [Fact]
    public async Task AutosaveNeverAcknowledgesEditsMadeDuringAnEarlierWrite()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writes = 0;
        var autosave = new DraftAutosave(() => ++writes == 1 ? first.Task : Task.CompletedTask, _ => { });
        autosave.Changed();
        var pending = autosave.TickAsync();
        autosave.Changed();
        Assert.Same(pending, autosave.TickAsync());
        first.SetResult();
        await pending;
        await autosave.TickAsync();
        await autosave.TickAsync();
        Assert.Equal(2, writes);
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
    [InlineData(true)]
    [InlineData(false)]
    public void StudioHonorsMachineAndPlanBoundariesBeforeSaving(bool scoped)
    {
        var other = new Project("Second", new RepositoryPath(_folder.CreateSubdirectory("second").FullName));
        _board.Save(other);
        var running = new WorkItem(_project.Id, "Occupy the worker");
        _board.Save(running);
        if (scoped) _board.RunPlan(_project.Id, new PlanRun { Cards = [running.Id] });
        else
        {
            _board.Machine(new MachineLimits { Workers = 1 }, "");
            _board.Start(running.Id);
        }
        for (var retry = 0; retry < 2; retry++)
        {
            var error = Assert.Throws<InvalidOperationException>(() => _board.StartSession(other.Id, "Second"));
            Assert.Contains(scoped ? "plan" : "worker", error.Message);
        }
        Assert.Equal(running.Id, Assert.Single(_store.Tasks()).Id);
        Assert.Empty(_board.Tasks(other.Id));
        _board.Stop(running.Id);
    }

    [Fact]
    public async Task ReviewSubmissionKeepsTheDraftOnFailureAndClearsItOnSuccess()
    {
        var card = new WorkItem(_project.Id, "Follow up").Start().Attach("thread").Complete("Ready");
        _store.Save([card]);
        await using var reloaded = TestBoard.Create(_store, _desktop, _logs.CreateLogger<Board>(), _desktop,
            new GitWorkspace(), new StackVerifier());
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var vm = new BoardViewModel(reloaded, _desktop, _desktop, _library, _desktop);
        vm.SelectCommand.Execute(card);
        vm.Feedback = "Retry this request";
        vm.PasteScreenshot([1, 2, 3], true);
        var file = Assert.Single(vm.FeedbackFiles);
        var blocker = reloaded.StartSession(_project.Id, "Other task");
        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.RequestChangesCommand.ExecuteAsync(null));
        Assert.Equal("Retry this request", _library.Data.ReviewDrafts[card.Id.Value].Text);
        Assert.Equal(file, Assert.Single(vm.FeedbackFiles));
        reloaded.Stop(blocker.Id);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (reloaded.Snapshot().Single(t => t.Id == blocker.Id).Stage == Stage.InProgress)
            await Task.Delay(20, timeout.Token);
        await vm.RequestChangesCommand.ExecuteAsync(null);
        Assert.Empty(_library.Data.ReviewDrafts);
        Assert.Empty(vm.Feedback);
        Assert.Empty(vm.FeedbackFiles);
        Assert.True(File.Exists(file.Path));
        Assert.Equal("Retry this request", _store.Tasks().Single(t => t.Id == card.Id).FollowUp);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailedReviewRemovalKeepsBackupAndRestoreWorkingUntilRetry(bool discard)
    {
        var card = new WorkItem(_project.Id, "One").Start().Complete("Ready");
        _store.Save([card]);
        await using var reloaded = TestBoard.Create(_store, _desktop, _logs.CreateLogger<Board>(), _desktop,
            new GitWorkspace(), new StackVerifier());
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var vm = new BoardViewModel(reloaded, _desktop, _desktop, _library, _desktop);
        vm.SelectCommand.Execute(card);
        await vm.FlushDraftAsync();
        using var journal = new DiagnosticJournal(_options);
        var service = new WorkspaceArchive(_options, journal);
        var older = Path.Combine(_folder.FullName, "earlier.zip");
        service.Backup(older);
        vm.Feedback = "Keep this paragraph";
        vm.PasteScreenshot([1, 2, 3], true);
        var photo = Assert.Single(vm.FeedbackFiles);
        await vm.FlushDraftAsync();
        var config = Path.ChangeExtension(_options.Value.FilePath, ".workspace.json");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using (File.Open(config, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            if (discard) vm.DiscardFeedbackCommand.Execute(null);
            else vm.RemoveFeedbackFileCommand.Execute(photo);
            while (!vm.DraftSaveFailed) await Task.Delay(20, timeout.Token);
        }
        var disk = WorkspaceLibrary.ReadValidated(config);
        var saved = Assert.Single(disk.ReviewDrafts[card.Id.Value].Files);
        Assert.True(File.Exists(saved.Path));
        service.Backup(Path.Combine(_folder.FullName, "after.zip"));
        Assert.True(service.Stage(older, _ => true));
        await vm.FlushDraftAsync();
        Assert.False(vm.DraftSaveFailed);
        Assert.False(File.Exists(saved.Path));
        Assert.Empty(WorkspaceLibrary.ReadValidated(config).Screenshots);
        service.Backup(Path.Combine(_folder.FullName, "after-flush.zip"));
    }

    [Fact]
    public async Task FeedbackIsIsolatedRestoredAndReleasedOnDiscard()
    {
        var a = new WorkItem(_project.Id, "One").Start().Complete("Ready");
        var b = new WorkItem(_project.Id, "Two");
        _store.Save([a, b]);
        await using var reloaded = TestBoard.Create(_store, _desktop, _logs.CreateLogger<Board>(), _desktop,
            new GitWorkspace(), new StackVerifier());
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var vm = new BoardViewModel(reloaded, _desktop, _desktop, _library, _desktop);
        vm.SelectCommand.Execute(a);
        vm.Feedback = "Keep this paragraph";
        vm.PasteScreenshot([1, 2, 3], true);
        var file = Assert.Single(vm.FeedbackFiles);
        vm.SelectCommand.Execute(b);
        Assert.Empty(vm.Feedback);
        Assert.Empty(vm.FeedbackFiles);
        Assert.True(File.Exists(file.Path));
        await vm.FlushDraftAsync();
        await _library.DisposeAsync();
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        var again = new BoardViewModel(reloaded, _desktop, _desktop, _library, _desktop);
        again.SelectCommand.Execute(a);
        Assert.Equal("Keep this paragraph", again.Feedback);
        Assert.Equal(file.Path, Assert.Single(again.FeedbackFiles).Path);
        again.DiscardFeedbackCommand.Execute(null);
        await again.FlushDraftAsync();
        Assert.Empty(_library.Data.ReviewDrafts);
        Assert.False(File.Exists(file.Path));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DeletingATaskRechecksScreenshotOwnershipAfterSaving(bool denyWrite, bool reuse)
    {
        var item = new WorkItem(_project.Id, "Sample");
        _board.Save(item);
        var screen = await OpenAsync(EditorMode.Edit);
        screen.Editor.Description = "Abandoned task draft";
        screen.PasteScreenshot([1, 2, 3], false);
        var file = Assert.Single(screen.Editor.Attachments);
        await screen.KeepDraftCommand.ExecuteAsync(null);
        _desktop.AllowDeletion = true;
        await screen.FlushDraftAsync();
        var config = Path.ChangeExtension(_options.Value.FilePath, ".workspace.json");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using (denyWrite ? File.Open(config, FileMode.Open, FileAccess.Read, FileShare.None) : null)
        {
            await screen.DeleteCommand.ExecuteAsync(null);
            if (denyWrite)
            {
                while (!screen.DraftSaveFailed) await Task.Delay(20, timeout.Token);
                Assert.True(File.Exists(file.Path));
            }
        }
        Assert.Empty(_store.Tasks());
        if (reuse) _board.Save(new WorkItem(_project.Id, "Shared").WithAttachments([file]));
        await screen.FlushDraftAsync();
        var data = WorkspaceLibrary.ReadValidated(config);
        Assert.Empty(data.Drafts);
        Assert.Equal(reuse, data.Screenshots.Count == 1);
        Assert.DoesNotContain(item.Id.Value, data.LastTasks.Values);
        Assert.Equal(reuse, File.Exists(file.Path));
    }

    [Fact]
    public async Task CloseKeepsRestoredTextAndOnlyConfirmedDiscardRemovesIt()
    {
        var screen = await OpenAsync(EditorMode.New);
        var description = new string('x', 500);
        screen.Editor.Description = description;
        screen.PasteScreenshot([1, 2, 3], false);
        var file = Assert.Single(screen.Editor.Attachments);
        await screen.KeepDraftCommand.ExecuteAsync(null);
        screen.EditCommand.Execute(EditorMode.New);
        screen.CancelCommand.Execute(null);
        await screen.KeepDraftCommand.ExecutionTask!;
        screen.EditCommand.Execute(EditorMode.New);
        Assert.Equal(description, screen.Editor.Description);
        Assert.Equal(file, Assert.Single(screen.Editor.Attachments));
        var config = Path.ChangeExtension(_options.Value.FilePath, ".workspace.json");
        using (File.Open(config, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await screen.DiscardTaskDraftCommand.ExecuteAsync(null);
            Assert.True(screen.Editing);
            Assert.Equal(description, screen.Editor.Description);
            Assert.True(File.Exists(file.Path));
            await screen.KeepDraftCommand.ExecuteAsync(null);
            Assert.True(screen.Editing);
        }
        await screen.DiscardTaskDraftCommand.ExecuteAsync(null);
        await screen.FlushDraftAsync();
        Assert.False(screen.Editing);
        Assert.Empty(WorkspaceLibrary.ReadValidated(config).Drafts);
        Assert.False(File.Exists(file.Path));
    }

    [Fact]
    public async Task FailedSettingsSaveDoesNotSurviveCancelOrClose()
    {
        var screen = await OpenAsync(EditorMode.Defaults);
        var settings = Path.ChangeExtension(_options.Value.FilePath, ".workspace.json");
        await _library!.SaveAsync();
        screen.Editor.AutomaticUpdates = true;
        using (File.Open(settings, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await screen.SaveCommand.ExecuteAsync(null);
            Assert.True(screen.Editing);
            Assert.NotEmpty(screen.Editor.Error);
            screen.CancelCommand.Execute(null);
        }
        Assert.False(_library.Data.AutomaticUpdates);
        await screen.FlushDraftAsync();
        Assert.False(WorkspaceLibrary.ReadValidated(settings).AutomaticUpdates);
        screen.EditCommand.Execute(EditorMode.Defaults);
        screen.Editor.AutomaticUpdates = true;
        await screen.SaveCommand.ExecuteAsync(null);
        Assert.True(WorkspaceLibrary.ReadValidated(settings).AutomaticUpdates);
    }

    [Fact]
    public async Task PlanReportKeepsCurrentAttemptEvidenceBeyondTheLastPage()
    {
        var item = new WorkItem(_project.Id, "Sample").Start().Complete("Ready").Accept();
        _store.Save([item]);
        void Log(string source, string text, int attempt = 1) =>
            _store.Save([], new Entry { WorkItemId = item.Id, Attempt = attempt, Source = source, Text = text });
        Log("Tests", "Passed 10");
        Log("Delivery", "Merged locally");
        Log("Tests", "Different attempt", 2);
        for (var index = 0; index < HistoryPage.SIZE; index++) Log("Output", "Noise");
        var screen = await OpenAsync(EditorMode.New);
        var report = await screen.PlanReportAsync([item]);
        Assert.Contains("Passed 10", report);
        Assert.Contains("Merged locally", report);
        Assert.DoesNotContain("Different attempt", report);
        Assert.DoesNotContain("Noise", report);
        Assert.Equal("Merged locally", Assert.Single(_store.ReportEvents(item.Id, item.Attempt, 1)).Text);
    }

    [Fact]
    public async Task SelectionChangesOnlyTheTwoCards()
    {
        _board.Save(new WorkItem(_project.Id, "First"));
        _board.Save(new WorkItem(_project.Id, "Second"));
        var screen = await OpenAsync(EditorMode.New);
        await screen.KeepDraftCommand.ExecuteAsync(null);
        var lanes = screen.Lanes;
        var cards = lanes.SelectMany(lane => lane.Cards).ToArray();
        screen.SelectCommand.Execute(cards[0].Task);
        Assert.True(cards[0].Selected);
        screen.SelectCommand.Execute(cards[1].Task);
        Assert.False(cards[0].Selected);
        Assert.True(cards[1].Selected);
        Assert.Same(lanes, screen.Lanes);
        Assert.Same(cards[1], screen.Lanes.SelectMany(lane => lane.Cards).Last());
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public async Task RecoversRevocationButNeverGrantsAccess(bool granted, bool requested, bool keep)
    {
        _board.Save(new WorkItem(_project.Id, "Task").WithFullAccess(granted));
        var screen = await OpenAsync(EditorMode.Edit);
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
        var restored = await OpenAsync(EditorMode.Edit);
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
        var screen = await OpenAsync(EditorMode.New);
        screen.Editor.Title = "Dependent";
        foreach (var candidate in screen.Editor.Candidates) candidate.Required = true;
        await screen.KeepDraftCommand.ExecuteAsync(null);
        _board.Delete(removed.Id);

        var restored = await OpenAsync(EditorMode.New);
        Assert.True(restored.Editor.HasMissingPrerequisites);
        restored.Editor.Description = "Updated";
        restored.RefreshIfChanged();
        await WaitForAutosaveAsync(restored);
        var reopened = await OpenAsync(EditorMode.New);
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

    [Fact]
    public async Task QueuedCardsExplainDependenciesAndLiveSchedulerHolds()
    {
        var prerequisite = new WorkItem(_project.Id, "Read rates");
        var deferred = new WorkItem(_project.Id, "Convert totals").WithDependencies([prerequisite.Id]);
        _board.Save(prerequisite);
        _board.Save(deferred);
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var screen = new BoardViewModel(_board, _desktop, _desktop, _library, _desktop);
        var cards = screen.Lanes[(int)Stage.Todo].Cards;
        var first = cards.Single(card => card.Task.Id == prerequisite.Id);
        Assert.Equal("Scheduler paused", first.Status);
        screen.SelectCommand.Execute(deferred);
        Assert.Contains("prerequisites", screen.QueueExplanation);
        Assert.Contains(prerequisite.Title, screen.QueueExplanation);
        Assert.Contains(prerequisite.Title, screen.Prerequisites);
        _board.SetQueuePaused(_project.Id, true);
        _board.Schedule(true);
        screen.RefreshIfChanged();
        Assert.Equal("Project paused", first.Status);
        _board.Machine(new MachineLimits { Pressure = true }, "Low memory");
        _board.SetQueuePaused(_project.Id, false);
        screen.RefreshIfChanged();
        Assert.Equal("Low memory", first.Status);
        _board.Schedule(false);
        screen.RefreshIfChanged();
        Assert.Equal("Scheduler paused", first.Status);
    }

    [Fact]
    public async Task AttentionNavigationCyclesAcrossProjectsAndSkipsResolvedItems()
    {
        var other = new Project("Reports", new RepositoryPath(_folder.CreateSubdirectory("reports").FullName));
        _board.Save(other);
        var first = new WorkItem(_project.Id, "Read quotes").Start().Complete("Ready");
        var second = new WorkItem(other.Id, "Publish summary").Start().Complete("Ready");
        _store.Save([first, second]);
        await using var reloaded = TestBoard.Create(_store, _desktop, _logs.CreateLogger<Board>(), _desktop,
            new GitWorkspace(), new StackVerifier());
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var screen = new BoardViewModel(reloaded, _desktop, _desktop, _library, _desktop);
        screen.SelectCommand.Execute(first);
        screen.NextAttentionCommand.Execute(null);
        Assert.Equal(other.Id, screen.Project!.Id);
        Assert.Equal(second.Id, screen.Selected!.Id);
        Assert.Equal(first.Id, screen.NextRequest!.Alert.Item.Id);
        screen.Answer = "unsent";
        screen.NextAttentionCommand.Execute(null);
        Assert.Equal(second.Id, screen.Selected.Id);
        screen.Answer = "";
        reloaded.Accept(first.Id);
        screen.NextAttentionCommand.Execute(null);
        Assert.Null(screen.NextRequest);
        Assert.Equal(second.Id, screen.Selected.Id);
    }

    [Fact]
    public async Task QuickTaskUsesNormalValidationAndProjectDefaults()
    {
        var screen = await OpenAsync(EditorMode.Quick);
        Assert.True(screen.Editor.QuickTask);
        await screen.SaveCommand.ExecuteAsync(null);
        Assert.True(screen.Editing);
        Assert.Contains("required", screen.Editor.Error);
        screen.Editor.Title = "Add a health endpoint";
        screen.Editor.Description = "Include a basic liveness check";
        await screen.SaveCommand.ExecuteAsync(null);
        Assert.False(screen.Editing);
        var item = Assert.Single(_board.Snapshot());
        Assert.False(item.FullAccess);
        Assert.Equal(Priority.Normal, item.Priority);
        Assert.Equal(_project.Policy.DefaultWorkflow, item.Workflow);
        Assert.Equal(screen.Editor.Description, item.Description);
        Assert.Equal(Stage.Todo, item.Stage);
    }

    [Fact]
    public async Task LegacyPaletteLabelsMigrateToStableIdentifiersOnSelection()
    {
        var screen = await OpenAsync(EditorMode.New);
        screen.Workspace.RecentCommands.AddRange(["Quick task", "Unknown command", "New task", "QuickTask"]);
        Assert.Equal([PaletteCommand.QuickTask, PaletteCommand.NewTask], screen.RecentActions());
        screen.RememberCommand(PaletteCommand.NewTask);
        Assert.Equal(["NewTask", "QuickTask"], screen.Workspace.RecentCommands);
        screen.RememberCommand(PaletteCommand.ProjectSettings);
        Assert.Equal(PaletteCommand.ProjectSettings, screen.RecentActions().First());
    }

    [Fact]
    public void ReadsAllLegacyActionsWithoutSavingSearchTerms()
    {
        string[] labels = [
            "Quick task", "New task", "New idea", "Ask project", "Git checkpoints", "Run plan",
            "Plan with Codex", "Run and preview", "Project chat", "Project memory", "Project activity",
            "Git history", "Developer workspace", "Float selected task log", "Project settings",
            "Local storage and shortcuts", "PowerShell terminals", "Project tools", "Read task fullscreen",
            "New project", "Next item needing attention", "Overview", "App settings", "Agents & workflows",
            "Workflow designer", "Reset layout", "Save Develop layout", "Restore Develop layout",
            "Save Review layout", "Restore Review layout", "Save Focus layout", "Restore Focus layout"
        ];
        var migrated = CommandHistory.Read(labels).ToArray();
        Assert.Equal(Enum.GetValues<PaletteCommand>(), migrated);
        var history = new List<string> { "retired name", "0", "999" };
        foreach (var command in migrated) CommandHistory.Record(history, command);
        Assert.Equal(migrated.Reverse().Take(WorkspaceData.HistoryCapacity), CommandHistory.Read(history));
        Assert.Equal(WorkspaceData.HistoryCapacity, history.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ObsoleteEditorPreservesTextAndNeverWritesOverCurrentBoard(bool deleted)
    {
        _board.Save(new WorkItem(_project.Id, "Initial"));
        var screen = await OpenAsync(EditorMode.Edit);
        var original = _board.Snapshot().Single();
        screen.Editor.Description = "My unsaved draft";
        if (deleted) _board.Delete(original.Id);
        else _board.EditTask(original, original.Edit("New title", "Changed elsewhere", Priority.Normal));
        await screen.SaveCommand.ExecuteAsync(null);
        Assert.True(screen.Editing);
        Assert.Contains("changed or was deleted", screen.Editor.Error);
        Assert.Equal("My unsaved draft", screen.Editor.Description);
        if (deleted) Assert.Empty(_store.Tasks());
        else Assert.Equal("Changed elsewhere", _store.Tasks().Single().Description);
    }

    [Fact]
    public async Task ProjectChatRestoresTextAndForksWithoutQueuingACard()
    {
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var board = new BoardViewModel(_board, _desktop, _desktop, _library, _desktop);
        var chat = board.EditIdeas();
        chat.ProjectChat = true;
        Assert.True(await chat.InitializeAsync());
        chat.CardFromMessageCommand.Execute(null);
        Assert.Empty(chat.Rows);
        chat.Input = "Review exchange rates\nKeep the current cache.";
        await chat.SaveCommand.ExecuteAsync(null);
        var reopened = board.EditIdeas();
        reopened.ProjectChat = true;
        Assert.True(await reopened.InitializeAsync());
        Assert.Equal(chat.Input, reopened.Input);
        reopened.ResetThreadCommand.Execute(null);
        Assert.Contains("thread", reopened.Status);
        reopened.CardFromMessageCommand.Execute(null);
        var first = Assert.Single(reopened.Rows);
        Assert.Equal("Review exchange rates", first.Title);
        reopened.AddCommand.Execute(null);
        var second = reopened.Rows.Last();
        second.Title = "Second";
        first.Prerequisites = "invalid";
        reopened.UpCommand.Execute(second);
        Assert.Contains("prerequisite", reopened.Status);
        first.Prerequisites = "";
        reopened.UpCommand.Execute(second);
        Assert.Same(second, reopened.Rows.First());
        await reopened.RefreshModelsCommand.ExecuteAsync(null);
        await reopened.ForkCommand.ExecuteAsync(null);
        Assert.StartsWith("Fork", reopened.Title);
        Assert.Empty(reopened.Rows);
        Assert.Empty(_board.Snapshot());
    }

    [Fact]
    public async Task IdeaAttachmentsIgnoreDuplicatesAndReportMissingFiles()
    {
        var board = await OpenAsync(EditorMode.New);
        await board.KeepDraftCommand.ExecuteAsync(null);
        var editor = board.EditIdeas();
        Assert.True(await editor.InitializeAsync());
        var path = Path.Combine(_folder.FullName, "spec.md");
        File.WriteAllText(path, "example");
        editor.AttachFiles([path, path]);
        var file = Assert.Single(editor.Files);
        editor.AttachFiles([Path.Combine(_folder.FullName, "missing.md")]);
        Assert.NotEmpty(editor.Status);
        _desktop.Picked = Enumerable.Range(1, TaskAttachment.MAX_COUNT)
            .Select(i => Path.Combine(_folder.FullName, $"more{i}.md")).ToArray();
        foreach (var extra in _desktop.Picked) File.WriteAllText(extra, "Notes");
        editor.AttachCommand.Execute(null);
        Assert.Contains("Attach up to", editor.Status);
        Assert.Equal(TaskAttachment.MAX_COUNT, editor.Files.Count);
        Assert.Throws<ArgumentException>(() => editor.Paste([]));
        foreach (var extra in editor.Files.Skip(1).ToArray()) editor.RemoveFileCommand.Execute(extra);
        editor.RemoveFileCommand.Execute(file);
        Assert.Empty(editor.Files);
    }

    [Fact]
    public async Task FilePickerDeduplicatesAndKeepsValidAttachmentsAfterFailures()
    {
        var board = await OpenAsync(EditorMode.New);
        var paths = Enumerable.Range(0, TaskAttachment.MAX_COUNT + 1)
            .Select(i => Path.Combine(_folder.FullName, $"spec{i}.md")).ToArray();
        foreach (var path in paths) await File.WriteAllTextAsync(path, "Requirements");
        _desktop.Picked = [paths[0], paths[0].ToUpperInvariant()];
        board.AttachFilesCommand.Execute(null);
        var first = Assert.Single(board.Editor.Attachments);
        _desktop.Picked = paths;
        board.AttachFilesCommand.Execute(null);
        Assert.Contains("Attach up to", board.Editor.Error);
        Assert.Equal(TaskAttachment.MAX_COUNT, board.Editor.Attachments.Count);
        board.RemoveFileCommand.Execute(first);
        _desktop.Picked = [Path.Combine(_folder.FullName, "missing.md")];
        board.AttachFilesCommand.Execute(null);
        Assert.NotEmpty(board.Editor.Error);
        Assert.DoesNotContain(first, board.Editor.Attachments);
        _desktop.Picked = [paths[^1]];
        board.AttachFilesCommand.Execute(null);
        Assert.Empty(board.Editor.Error);
        Assert.Equal(paths[^1], board.Editor.Attachments.Last().Path);
    }

    [Fact]
    public void ReportCarriesUsageAcrossPagesAndDistinguishesPartialCountersFromUnknownOnes()
    {
        var complete = new WorkItem(_project.Id, "Verified").Start().Complete("Done").Accept();
        var running = new WorkItem(_project.Id, "In progress").Start();
        _store.Save([complete, running]);
        var resumed = new EventContext
        {
            ThreadId = "resumed", TurnId = "turn", Resumed = true, Kind = EventKind.Usage,
            Total = new TokenCounts { Total = 100 }
        };
        Append("Usage", "", resumed);
        for (var i = 1; i < HistoryPage.SIZE; i++) Append("Log", "Working");
        Append("Usage", "", resumed with { Total = new TokenCounts { Total = 125 } });
        Append("Usage", "", resumed with
        {
            ThreadId = "new", Resumed = false, Role = "Developer", Model = "local",
            Total = new TokenCounts { Total = 30 }
        });
        Append("Delivery", "Merged and verified.");
        Append("Delivery", "Merged and verified. Check worktree cleanup. Busy");
        Append("Delivery", "Pending");
        Append("Delivery", "Done", new EventContext
        {
            Kind = EventKind.AutomaticDelivery, ThreadId = "new", TurnId = "turn"
        });
        var report = ProjectReport.Create([complete, running], _board, default);
        Assert.Contains("Done 1/2", report);
        Assert.Contains("Delivered automatically 3", report);
        Assert.Contains("1/2 cards with counters", report);
        Assert.Contains("55 partial", report);
        Assert.Contains("unknown", report);
        Assert.Contains("25   ·   Unknown · Default", report);
        Assert.Contains("30   ·   Developer · local", report);
        Assert.Throws<OperationCanceledException>(() =>
            ProjectReport.Create([complete], _board, new CancellationToken(true)));

        void Append(string source, string text, EventContext? context = null) =>
            _store.Save([], new Entry
            {
                WorkItemId = complete.Id, Attempt = complete.Attempt, Source = source, Text = text, Context = context
            });
    }

    [Fact]
    public async Task StarterRequiresMatchingMainComponentBeforeCreatingARepository()
    {
        var editor = (await OpenAsync(EditorMode.Add)).Editor;
        editor.Source = "From idea";
        editor.Path = _folder.FullName;
        editor.Title = "Prototype";
        Assert.Equal("Create and discuss", editor.SaveLabel);
        Assert.Equal("Empty repository", editor.StarterLabel);
        editor.Starter = new ProjectSetup();
        var profile = editor.Starter.Profile();
        editor.Limit = "invalid";
        Assert.Throws<ArgumentException>(() => editor.ProjectDraft());
        editor.Limit = "1";
        foreach (var other in new[]
        {
            profile with { Folder = "src" }, profile with { Language = "Python" }, profile with { Preset = "Other" }
        })
        {
            editor.Languages = new LanguagePlan { Main = other };
            Assert.Contains("matching starter", Assert.Throws<ArgumentException>(() => editor.ProjectDraft()).Message);
        }
        editor.Languages = new LanguagePlan { Main = profile };
        Assert.Equal(editor.Starter, editor.ProjectDraft().Policy.Starter);
        Assert.False(Directory.Exists(Path.Combine(editor.Path, editor.Title)));
    }

    [Fact]
    public async Task IdeaPlanPreservesOrderWhenPrerequisitesCannotMoveAndHonorsRowLimit()
    {
        var board = await OpenAsync(EditorMode.New);
        await board.KeepDraftCommand.ExecuteAsync(null);
        var editor = board.EditIdeas();
        Assert.True(await editor.InitializeAsync());
        editor.ProfileName = editor.Profiles.Last().Name;
        editor.ProfileName = "missing";
        Assert.Equal(editor.Profiles.Last().Name, editor.ProfileName);
        editor.AddCommand.Execute(null);
        editor.AddCommand.Execute(null);
        var first = editor.Rows.First();
        var second = editor.Rows.Last();
        editor.UpCommand.Execute(first);
        editor.DownCommand.Execute(second);
        foreach (var invalid in new[] { "0", "3", "x", "1" })
        {
            second.Prerequisites = invalid;
            editor.UpCommand.Execute(second);
            Assert.NotEmpty(editor.Status);
            Assert.Same(first, editor.Rows.First());
            Assert.Equal(invalid, second.Prerequisites);
        }
        editor.RemoveCommand.Execute(first);
        Assert.Contains("Remove links", editor.Status);
        Assert.Equal(2, editor.Rows.Count);
        for (var i = 2; i < Selkie.Models.Ideas.IdeaDraft.MAX_TASKS; i++) editor.AddCommand.Execute(null);
        editor.AddCommand.Execute(null);
        Assert.Contains("50 tasks", editor.Status);
        editor.Input = "Extra";
        editor.CardFromMessageCommand.Execute(null);
        Assert.Equal(Selkie.Models.Ideas.IdeaDraft.MAX_TASKS, editor.Rows.Count);
    }

    private async Task<BoardViewModel> OpenAsync(EditorMode mode)
    {
        // Match application shutdown before reopening the same workspace with a new writer.
        if (_library != null) await _library.DisposeAsync();
        _library = new WorkspaceLibrary(_options, new AttachmentStore(_options));
        _library.Data.LastProject = _project.Id;
        var screen = new BoardViewModel(_board, _desktop, _desktop, _library, _desktop);
        if (mode == EditorMode.Edit) screen.SelectCommand.Execute(Assert.Single(_board.Snapshot()));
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
