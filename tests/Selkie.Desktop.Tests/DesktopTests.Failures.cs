using System.IO;
using System.Windows;
using Selkie.App.Hosting;
using Selkie.App.Views;
using Selkie.Presentation;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    private static void CheckStartupNotices(Selkie.App.App app, string recoveryFile)
    {
        var dialogs = new TestDialogs();
        app.ShowRecovery(recoveryFile, dialogs);
        Assert.Contains(recoveryFile, dialogs.LastPrompt);
        Assert.Null(dialogs.ExternalTarget);
        dialogs.Answer = MessageBoxResult.Yes;
        app.ShowRecovery(recoveryFile, dialogs);
        Assert.Equal(Path.GetDirectoryName(recoveryFile), dialogs.ExternalTarget);
        CompleteOnDispatcher(StartupProgress.WaitAsync(Task.CompletedTask, "Immediate"));
        Assert.Empty(app.Windows.OfType<StartupProgress>());
        foreach (var closed in new[] { false, true })
        {
            var operation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var progress = StartupProgress.WaitAsync(operation.Task, "Opening test board");
            Pump(() => app.Windows.OfType<StartupProgress>().Any(w => w.IsVisible));
            var notice = Assert.Single(app.Windows.OfType<StartupProgress>());
            Assert.Equal("Opening test board", notice.Message.Text);
            if (closed)
            {
                notice.Close();
                operation.SetResult();
                CompleteOnDispatcher(progress);
            }
            else
            {
                operation.SetException(new IOException("Failed to open"));
                Assert.Throws<IOException>(() => CompleteOnDispatcher(progress));
            }
            Assert.Empty(app.Windows.OfType<StartupProgress>());
        }
    }

    private static void CheckStudioFailures(Window owner, BoardViewModel board, string database)
    {
        var key = board.Project!.Id;
        var launches = board.Workspace.Launches;
        var requests = board.Workspace.Requests;
        var previous = launches.GetValueOrDefault(key);
        var saved = requests.GetValueOrDefault(key);
        launches.Remove(key);
        var run = new PendingRun();
        var dialogs = new TestDialogs { Answer = MessageBoxResult.Yes };
        var studio = new StudioWindow(owner, board, new RunSession(run)) { ShowActivated = false, Dialogs = dialogs };
        try
        {
            studio.Show();
            studio.ServicesTab.IsSelected = true;
            studio.UpdateLayout();
            CompleteOnDispatcher(board.SaveLayoutAsync());
            var blocked = Path.ChangeExtension(database, ".workspace.json.tmp");
            Directory.CreateDirectory(blocked);
            try
            {
                Click(studio, "Prepare profiles…");
                Pump(() => studio.Pages.IsEnabled);
                Assert.Contains("Save these profiles", dialogs.LastPrompt);
                Assert.True(studio.Checkout.IsEnabled);
                Assert.False(launches.ContainsKey(key));
            }
            finally { Directory.Delete(blocked); }

            Click(studio, "Prepare profiles…");
            Pump(() => studio.Pages.IsEnabled);
            Assert.StartsWith("Profiles saved", studio.Notice.Text);
            var profile = Assert.Single(launches[key]);
            studio.LaunchTab.IsSelected = true;
            studio.UpdateLayout();
            studio.Endpoint.Clear();
            studio.Command.Text = "replacement";
            Directory.CreateDirectory(blocked);
            try
            {
                Click(studio, "Save profile");
                Pump(() => studio.Pages.IsEnabled);
                Assert.Equal(profile, Assert.Single(launches[key]));
                Assert.True(studio.Checkout.IsEnabled);
            }
            finally { Directory.Delete(blocked); }
            Click(studio, "Save profile");
            Pump(() => studio.Pages.IsEnabled);
            Assert.Equal("replacement", Assert.Single(launches[key]).Command);

            studio.InspectorTab.IsSelected = true;
            studio.TestSettings.IsExpanded = true;
            studio.TestServices.IsChecked = true;
            studio.UpdateLayout();
            requests[key] = [new SavedRequest { Name = "bad address", Address = "invalid", Expect = "ok" }];
            Click(studio, "Test saved assertions");
            Pump(() => studio.Pages.IsEnabled);
            Assert.Contains("Local check failed", studio.RequestResult.Text);
            Assert.True(studio.Checkout.IsEnabled);
            Assert.Equal(profile.Name, Assert.Single(run.Stopped));
            Assert.False(run.Running);

            studio.ServicesTab.IsSelected = true;
            studio.UpdateLayout();
            Click(studio, "Restore dependencies…");
            Assert.False(studio.Pages.IsEnabled);
            Assert.False(studio.Checkout.IsEnabled);
            Assert.True(run.Running);
            studio.Close();
            Pump(() => studio.Pages.IsEnabled);
            Assert.True(studio.Checkout.IsEnabled);
            Assert.StartsWith("Restore ", run.Stopped.Last());
            Assert.False(run.Running);
        }
        finally
        {
            if (studio.IsVisible) studio.Close();
            if (previous == null) launches.Remove(key);
            else launches[key] = previous;
            if (saved == null) requests.Remove(key);
            else requests[key] = saved;
            CompleteOnDispatcher(board.SaveLayoutAsync());
        }
    }
}
