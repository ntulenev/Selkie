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
            await using var board = new Board(store, agent, logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new DotNetVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, desktop, desktop);
            Assert.True(screen.Welcome);
            screen.EditCommand.Execute("Add");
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

            screen.EditCommand.Execute("New");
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
            screen.EditCommand.Execute("New");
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
            screen.EditCommand.Execute("Edit");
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

            var alerts = new List<Selkie.Presentation.TaskAlert>();
            screen.Attention += alerts.Add;
            screen.RunCommand.Execute(null);
            await WaitForAsync(screen, () => screen.Approval);
            var alert = Assert.Single(alerts);
            Assert.Equal("Approval needed", alert.Status);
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
