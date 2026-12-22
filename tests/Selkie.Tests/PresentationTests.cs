using Selkie.Models.Workflows;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Tests;

public sealed class PresentationTests
{
    [Fact]
    public async Task MemoryEditorPreviewsChangesAndRestoresHistoryWithoutChangingOriginalAnswers()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var logs = new LoggerFactory();
            var desktop = new TestDesktop { Folder = folder.FullName };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "board.db") }));
            var project = new Selkie.Models.Projects.Project("Rates",
                new Selkie.Models.Projects.RepositoryPath(folder.FullName));
            store.Save(project);
            var done = new WorkItem(project.Id, "Read ECB rates").Start().Complete("Original answer").Accept();
            store.Save([done, new WorkItem(project.Id, "Skip").Start().Complete("Pending")]);
            desktop.Data.LastProject = project.Id;
            await using var board = TestBoard.Create(store, new FakeAgent(), logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, desktop, desktop);
            var editor = screen.EditMemory();
            var suggestion = screen.EditMemory();
            suggestion.Suggestion = new("Keep reads consistent", "Prefer a single snapshot");
            suggestion.AdoptCommand.Execute("personal");
            Assert.Equal("Keep reads consistent", suggestion.EntryText);
            suggestion.AdoptCommand.Execute("standards");
            Assert.Contains("Keep reads consistent", suggestion.Guidelines);
            suggestion.AdoptCommand.Execute("decision");
            Assert.Equal("Keep reads consistent", Assert.Single(suggestion.Decisions).Reason);
            suggestion.ProposedNote = "";
            suggestion.AdoptCommand.Execute("decision");
            Assert.Single(suggestion.Decisions);
            suggestion.LibraryQuery = "filtered";
            editor.EntryName = "Reusable pattern";
            editor.EntryText = "Check EF concurrency.";
            editor.StoreNoteCommand.Execute(null);
            var other = screen.EditMemory();
            other.Chosen = Assert.Single(other.Entries);
            Assert.DoesNotContain("Check EF", other.Architecture);
            other.UseNoteCommand.Execute("architecture");
            Assert.Contains("Check EF", other.Architecture);
            Assert.DoesNotContain("Check EF", editor.Architecture);
            Assert.False(editor.Changed);
            editor.Architecture = "Read-only MCP adapter";
            editor.Stack = ".NET 10";
            editor.Notes = "Legacy notes";
            editor.Guidelines = "Use async";
            editor.AddDecisionCommand.Execute(null);
            Assert.False(await editor.SaveAsync());
            var decision = Assert.Single(editor.Decisions);
            decision.Title = "Single snapshot";
            decision.Reason = "Readers never see partial updates";
            var row = Assert.Single(editor.Outcomes);
            Assert.Equal("Automatic", row.State);
            row.Text = "Hourly updates";
            Assert.True(editor.Changed);
            editor.Filter = "ECB";
            Assert.Same(row, editor.Selected);
            await editor.PreviewCommand.ExecuteAsync(null);
            Assert.Contains(".NET 10", editor.Context);
            Assert.Contains("Single snapshot", editor.Context);
            Assert.DoesNotContain("Hourly updates", editor.Context);
            decision.ToggleCommand.Execute(null);
            editor.ShareSummaries = true;
            await editor.PreviewCommand.ExecuteAsync(null);
            Assert.DoesNotContain("Single snapshot", editor.Context);
            Assert.Contains("Hourly updates", editor.Context);
            Assert.DoesNotContain("Pending", editor.Context);
            Assert.Empty(Assert.Single(store.Projects()).Policy.Knowledge.Architecture);
            Assert.True(await editor.SaveAsync(), editor.Status);
            screen.RefreshIfChanged();
            var reopened = screen.EditMemory();
            Assert.False(reopened.Changed);
            Assert.Equal("Read-only MCP adapter", reopened.Architecture);
            Assert.NotNull(Assert.Single(reopened.Decisions).Retired);
            var saved = Assert.Single(reopened.Outcomes);
            Assert.Equal("Edited", saved.State);
            Assert.Equal("Original answer", saved.Task.Result);
            saved.AutomaticCommand.Execute(null);
            Assert.Equal("Original answer", saved.Text);
            saved.Excluded = true;
            await reopened.PreviewCommand.ExecuteAsync(null);
            Assert.DoesNotContain("Original answer", reopened.Context);
            reopened.RemoveDecisionCommand.Execute(reopened.Decisions.Single());
            Assert.True(await reopened.SaveAsync());
            Assert.Empty(Assert.Single(store.Projects()).Policy.Knowledge.Decisions);
            Assert.Equal("", store.Tasks().Single(t => t.Id == done.Id).SummaryOverride);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NewProjectCreatesTheSelectedCheckoutAndOpensOnlyAnUnsentIdea(bool discuss)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var logs = new LoggerFactory();
            var desktop = new TestDesktop { Folder = folder.FullName };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "board.db") }));
            await using var board = TestBoard.Create(store, new FakeAgent(), logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, desktop, desktop);
            IdeaEditor? opened = null;
            screen.DiscussionRequested += value => opened = value;
            screen.EditCommand.Execute(EditorMode.Add);
            var editor = screen.Editor;
            editor.Source = editor.Sources[discuss ? 2 : 1];
            screen.BrowseCommand.Execute(null);
            Assert.Empty(editor.Title);
            editor.Title = "Demo";
            if (discuss)
            {
                await screen.SaveCommand.ExecuteAsync(null);
                Assert.True(screen.Editing);
                Assert.False(Directory.Exists(editor.Destination));
            }
            editor.IdeaText = "Discuss a rates server";
            await screen.SaveCommand.ExecuteAsync(null);
            Assert.False(screen.Editing, editor.Error);
            Assert.Equal(Path.Combine(folder.FullName, "Demo"), screen.Project!.Path.Value);
            Assert.Empty(board.Tasks(screen.Project.Id));
            if (discuss)
            {
                Assert.NotNull(opened);
                Assert.True(await opened.InitializeAsync());
                Assert.Equal(editor.IdeaText, opened.Input);
                Assert.Empty(opened.Messages);
                Assert.Single(opened.Saved);
            }
            else
            {
                Assert.Null(opened);
                Assert.Empty(board.Ideas(screen.Project.Id));
            }
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task ProjectStandardsAreReusableAndNewTasksInheritTheSavedWorkflow()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var logs = new LoggerFactory();
            var desktop = new TestDesktop { Folder = folder.FullName };
            File.WriteAllText(Path.Combine(folder.CreateSubdirectory(".git").FullName, "HEAD"), "ref: refs/heads/main");
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "board.db") }));
            await using var board = TestBoard.Create(store, new FakeAgent(), logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, desktop, desktop);
            screen.EditCommand.Execute(EditorMode.Add);
            screen.BrowseCommand.Execute(null);
            var editor = screen.Editor;
            editor.PresetName = "Desktop";
            editor.Stack = "WPF";
            editor.Guidelines = "Use MVVM";
            editor.Skills = "bad skill";
            screen.SaveStandardsCommand.Execute(null);
            Assert.Empty(editor.Presets);
            editor.Skills = "design, design";
            screen.SaveStandardsCommand.Execute(null);
            editor.Workflow = editor.Workflows.First(w => w.Label == "Implement and review");
            await screen.SaveCommand.ExecuteAsync(null);
            Assert.False(screen.Editing, editor.Error);
            var policy = Assert.Single(store.Projects()).Policy;
            Assert.Equal("design", Assert.Single(policy.Standards.SkillNames()));
            screen.EditCommand.Execute(EditorMode.New);
            Assert.Equal(policy.DefaultWorkflow, screen.Editor.Workflow.Plan);
            screen.CancelCommand.Execute(null);
            screen.EditCommand.Execute(EditorMode.Add);
            screen.UseStandardsCommand.Execute("Desktop");
            Assert.Equal("WPF", screen.Editor.Stack);
            Assert.Equal("Use MVVM", screen.Editor.Guidelines);
            Assert.Null(screen.Editor.Workflow.Plan);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task ReopensIdeasPreservesEditsRemapsNumbersAndTracksNewRounds()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var logs = new LoggerFactory();
            var desktop = new TestDesktop { Folder = folder.FullName };
            File.WriteAllText(Path.Combine(folder.CreateSubdirectory(".git").FullName, "HEAD"), "ref: refs/heads/main");
            var agent = new FakeAgent
            {
                Run = (attempt, _) =>
                {
                    Assert.True(attempt.ReadOnly);
                    Assert.Equal("other", attempt.Profile!.Model);
                    Assert.Equal("high", attempt.Profile.Effort);
                    Assert.Single(attempt.Item.Attachments);
                    return Task.FromResult("""
                        [{"title":"Setup","description":"Bootstrap","criteria":"Builds","model":"invalid"},
                         {"title":"Readme","description":"Describe","criteria":"Readable"},
                         {"title":"Run","description":"Serve","criteria":"Ready","dependsOn":[1],
                          "workflow":"Feature delivery"}]
                        """);
                }
            };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "board.db") }));
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, desktop, desktop);
            screen.EditCommand.Execute(EditorMode.Add);
            screen.BrowseCommand.Execute(null);
            screen.SaveCommand.Execute(null);
            var editor = screen.EditIdeas();
            await editor.InitializeAsync();
            editor.Title = "Demo";
            editor.Input = "Create a demo";
            editor.Picker.Model = editor.Picker.Models.Single(m => m.Value == "other");
            editor.Picker.Effort = editor.Picker.Efforts.Single(e => e.Value == "high");
            editor.Paste([1, 2, 3]);
            Assert.True(await editor.SaveAsync());
            editor = screen.EditIdeas();
            await editor.InitializeAsync();
            await editor.OpenCommand.ExecuteAsync(Assert.Single(editor.Saved));
            Assert.Equal("Create a demo", editor.Input);
            await editor.GenerateCommand.ExecuteAsync(null);
            Assert.True(editor.HasPlan, editor.Status);
            Assert.Equal("", editor.Rows[0].Picker.Model.Value);
            Assert.Empty(editor.AccessWarning);
            editor.Rows[0].FullAccess = true;
            editor.DownCommand.Execute(editor.Rows[0]);
            Assert.True(editor.Rows[1].FullAccess);
            Assert.Contains("Full access for task 2.", editor.AccessWarning);
            Assert.Equal("2", editor.Rows[2].Prerequisites);
            editor.RemoveCommand.Execute(editor.Rows[1]);
            Assert.Equal(3, editor.Rows.Count);
            editor.RemoveCommand.Execute(editor.Rows[0]);
            Assert.Equal("1", editor.Rows[1].Prerequisites);
            editor.Rows[0].Title = "First edited task";
            Assert.True(await editor.SaveAsync());
            await editor.NewCommand.ExecuteAsync(null);
            await editor.OpenCommand.ExecuteAsync(Assert.Single(editor.Saved));
            Assert.Equal("First edited task", editor.Rows[0].Title);
            Assert.All(editor.Rows, row => Assert.False(row.FullAccess));
            editor.ToggleGrantsCommand.Execute(null);
            Assert.All(editor.Rows, row => Assert.Equal(row.CanGrant, row.FullAccess));
            Assert.Equal("Clear grants", editor.GrantAction);
            editor.ToggleGrantsCommand.Execute(null);
            Assert.Empty(editor.AccessWarning);
            var first = editor.Rows[0];
            first.FullAccess = true;
            first.Choice = first.Workflows.First(w => w.Plan?.Developer.Access == ProfileAccess.ReadOnly);
            Assert.False(first.FullAccess);
            first.FullAccess = true;
            Assert.False(first.FullAccess);
            Assert.NotNull(first.AccessRestriction);
            first.Choice = first.Workflows.First(w => w.Plan == null);
            first.FullAccess = true;
            Assert.True(await editor.ApproveAsync(false), editor.Status);
            Assert.Equal(2, editor.Linked.Count);
            Assert.True(editor.Linked.First().FullAccess);
            Assert.False(editor.Linked.Last().FullAccess);
            Assert.Equal("Feature delivery", editor.Linked.Last().Workflow!.Name);
            Assert.False(editor.HasPlan);
            editor.AddCommand.Execute(null);
            editor.Rows[0].Title = "New feature";
            editor.Rows[0].Description = "Extend";
            editor.Rows[0].Criteria = "Verified";
            Assert.True(await editor.ApproveAsync(false));
            Assert.Equal(3, editor.Linked.Count);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task ValidatesDraftAndDrivesApprovalThroughReviewAndDeletion()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var logs = new LoggerFactory();
            var desktop = new TestDesktop { Folder = folder.FullName };
            var agent = new FakeAgent
            {
                Run = async (attempt, _) =>
                {
                    attempt.Log("Text", "pending");
                    var reply = await attempt.Ask(Block.Approval, "Apply change?");
                    attempt.Log("Agent", reply.Text);
                    return reply.Text;
                }
            };
            var store = new SqliteStore(Options.Create(new StorageOptions
            {
                FilePath = Path.Combine(folder.FullName, "board.db")
            }));
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, desktop, desktop);
            Assert.True(screen.Welcome);
            screen.EditCommand.Execute(EditorMode.Add);
            screen.BrowseCommand.Execute(null);
            var projectPicker = screen.Editor.Picker;
            projectPicker.Model = projectPicker.Models[1];
            projectPicker.Effort = projectPicker.Efforts.Single(e => e.Value == "medium");
            screen.SaveCommand.Execute(null);
            Assert.True(screen.Editing);
            Assert.NotEmpty(screen.Editor.Error);
            Assert.Empty(board.Projects());
            File.WriteAllText(Path.Combine(folder.CreateSubdirectory(".git").FullName, "HEAD"), "ref: refs/heads/main");
            screen.SaveCommand.Execute(null);
            Assert.False(screen.Editing);
            Assert.True(screen.HasProject);
            var owner = screen.Project!;
            Assert.True(new BoardViewModel(board, desktop, desktop, desktop, desktop).HasProject);
            screen.ShowOverviewCommand.Execute(null);
            Assert.True(new BoardViewModel(board, desktop, desktop, desktop, desktop).Overview);
            Assert.Single(screen.Dashboard.Projects);
            screen.ChooseCommand.Execute(owner);

            screen.EditCommand.Execute(EditorMode.New);
            var taskPicker = screen.Editor.Picker;
            Assert.Equal("", taskPicker.Model.Value);
            Assert.Contains("GPT-5.4", taskPicker.Model.Label);
            Assert.Contains("Medium", taskPicker.Effort.Label);
            taskPicker.Model = taskPicker.Models.Single(m => m.Value == "other");
            Assert.Equal(["low", "high"], taskPicker.Efforts.Select(e => e.Value));
            Assert.Equal("low", taskPicker.Effort.Value);
            screen.PasteScreenshot([1, 2, 3], false);
            var image = Assert.Single(screen.Editor.Attachments);
            Assert.True(File.Exists(image.Path));
            screen.KeepDraftCommand.Execute(null);
            screen.EditCommand.Execute(EditorMode.New);
            Assert.Equal(image, Assert.Single(screen.Editor.Attachments));
            screen.RemoveFileCommand.Execute(image);
            screen.RefreshIfChanged();
            Assert.False(File.Exists(image.Path));
            screen.Editor.Title = "Update";
            Assert.False(screen.Editor.FullAccess);
            screen.Editor.FullAccess = true;
            screen.Editor.Priority = Priority.High;
            screen.SaveCommand.Execute(null);
            Assert.Equal(Priority.High, screen.Selected!.Priority);
            screen.EditCommand.Execute(EditorMode.Edit);
            Assert.True(screen.Editor.FullAccess);
            Assert.Equal("other", screen.Editor.Picker.Model.Value);
            Assert.Equal("low", screen.Editor.Picker.Effort.Value);
            desktop.Offline = true;
            await screen.RefreshModelsCommand.ExecuteAsync(null);
            Assert.NotEmpty(screen.ModelError);
            Assert.True(screen.Editor.FullAccess);
            Assert.Equal("other", screen.Editor.Picker.Model.Value);
            screen.Editor.Title = "Unsaved";
            screen.CancelCommand.Execute(null);
            Assert.Equal("Update", screen.Selected.Title);
            screen.ShowOverviewCommand.Execute(null);
            var grant = Assert.Single(screen.Dashboard.Grants);
            Assert.Equal("Full access", grant.Access.Label);
            screen.OpenTaskCommand.Execute(grant);
            Assert.True(screen.Access!.CanChange);
            await screen.ChangeAccessAsync(screen.Access);
            Assert.Empty(screen.Dashboard.Grants);
            Assert.Equal("Full access off", screen.Access!.Label);
            Assert.False(Assert.Single(screen.Lanes.SelectMany(lane => lane.Cards)).Access.Granted);
            await screen.ChangeAccessAsync(screen.Access);
            Assert.True(screen.Selected!.FullAccess);

            var alerts = new List<Selkie.Presentation.TaskAlert>();
            screen.Attention += alerts.Add;
            screen.RunCommand.Execute(null);
            await WaitForAsync(screen, () => screen.Approval);
            var alert = Assert.Single(alerts);
            Assert.Equal("Approval needed", alert.Status);
            Assert.True(alert.Access.Granted);
            Assert.False(alert.Access.CanChange);
            Assert.True(alert.Access.ShowHint);
            Assert.Equal(1, Assert.Single(screen.Sidebar).Unread);
            screen.SelectCommand.Execute(null);
            screen.OpenAlert(alert);
            Assert.True(screen.Approval);
            Assert.False(Assert.Single(screen.Sidebar).HasUnread);
            Assert.Contains("pending", screen.History);
            Assert.Equal("pending", Assert.Single(screen.Conversation, m => m.Source == "Agent").Text);
            Assert.False(screen.Editable);
            screen.ShowOverviewCommand.Execute(null);
            var request = Assert.Single(screen.Requests);
            Assert.True(request.Approval);
            request.DeclineCommand.Execute(null);
            Assert.Throws<InvalidOperationException>(() => request.ApproveCommand.Execute(null));
            screen.OpenAlert(alert);
            await WaitForAsync(screen, () => screen.Review);
            Assert.Equal("Ready for review", alerts.Last().Status);
            Assert.Equal(2, alerts.Count);
            Assert.Equal("Decline", screen.Selected.Result);
            Assert.DoesNotContain("pending", screen.History);
            Assert.Equal("Decline", Assert.Single(screen.Conversation, m => m.Source == "Agent").Text);
            Assert.Contains("Apply change?", screen.History);
            screen.DoneCommand.Execute(null);
            Assert.Equal(Stage.Done, screen.Selected.Stage);
            screen.DeleteCommand.Execute(null);
            Assert.True(screen.HasTask);
            desktop.Confirm = true;
            screen.DeleteCommand.Execute(null);
            Assert.False(screen.HasTask);
            Assert.Empty(screen.History);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static async Task WaitForAsync(BoardViewModel screen, Func<bool> reached)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!reached())
        {
            await Task.Delay(10, timeout.Token);
            screen.RefreshIfChanged();
        }
    }
}
