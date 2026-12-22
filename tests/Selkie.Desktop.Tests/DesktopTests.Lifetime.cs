using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.App.Views;
using Selkie.Persistence;
using Selkie.Presentation;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    private static void CheckDesktopLifetime(BoardViewModel screen, string directory)
    {
        var settings = Options.Create(new StorageOptions { FilePath = Path.Combine(directory, "lifetime.db") });
        var library = new WorkspaceLibrary(settings, new AttachmentStore(settings));
        var window = new Window
        {
            ShowInTaskbar = false, ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
            Width = 480, Height = 360
        };
        try
        {
            var defaults = library.SaveDefaultsAsync(new WorkspaceData
            {
                DefaultModel = "model", Notifications = false, MinimizeToTray = true
            });
            library.Data.SidebarHidden = true;
            var deferred = library.SaveAsync();
            CompleteOnDispatcher(Task.WhenAll(defaults, deferred));
            var stored = WorkspaceLibrary.ReadValidated(Path.ChangeExtension(settings.Value.FilePath, ".workspace.json"));
            Assert.True(stored.SidebarHidden);
            Assert.True(stored.MinimizeToTray);
            Assert.False(stored.Notifications);
            Assert.Equal("model", stored.DefaultModel);

            using var logs = new LoggerFactory();
            using var updates = new DesktopUpdates(logs.CreateLogger<DesktopUpdates>());
            using var tray = new DesktopTray(window, screen, library, updates, visible: false);
            window.Show();
            window.WindowState = WindowState.Minimized;
            Pump(() => !window.IsVisible);
            tray.Restore();
            Pump(() => window.IsVisible && window.WindowState == WindowState.Normal);
            CheckDrawing(window);
        }
        finally
        {
            window.Close();
            CompleteOnDispatcher(library.DisposeAsync().AsTask());
        }
    }

    private static void ExerciseReviewActions(Window window)
    {
        var fixture = new ReleaseReviewTests();
        var board = fixture.Screen;
        var dialogs = new TestDialogs();
        try
        {
            File.WriteAllText(Path.Combine(board.Project!.Path.Value, "Rates.csproj"),
                """<Project><ItemGroup><ProjectReference Include="Data.csproj" /></ItemGroup></Project>""");
            var survey = new SurveyWindow(window, board) { ShowActivated = false, Dialogs = dialogs };
            survey.Show();
            try
            {
                Pump(() => survey.Scan.IsEnabled, () => survey.Notice.Text);
                Assert.Contains("Rates.csproj → Data", survey.Report.Text);
                Assert.NotEmpty(survey.Diagram.Children);
            }
            finally { survey.Close(); }
            var runs = new RunSession(new LocalRunFactory(new WindowsCredentials()));
            var studio = new StudioWindow(window, board, runs) { ShowActivated = false, Dialogs = dialogs };
            studio.Show();
            try
            {
                Click(studio, "Coding chat");
                studio.SessionTabs.SelectedIndex = 1;
                studio.UpdateLayout();
                Click(studio, "Commit file");
                Assert.Contains("Inspect", studio.Notice.Text);
                Click(studio, "Inspect");
                Pump(() => studio.Patches.Items.Count > 0, () => studio.Notice.Text);
                Assert.Contains("new", studio.Patch.Text);
                Click(studio, "Revert file");
                Assert.Contains("Discard unstaged", dialogs.LastPrompt);
                dialogs.Answer = MessageBoxResult.Yes;
                Click(studio, "Commit file");
                Assert.Contains("Commit a.cs", dialogs.LastPrompt);
                dialogs.Answer = MessageBoxResult.No;
                studio.SourceCode.Clear();
                Click(studio, "Quote selection");
                Assert.Contains("Select code", studio.Notice.Text);
                studio.SourceCode.Text = "int count = 42;";
                studio.SourceCode.SelectAll();
                Click(studio, "Quote selection");
                Assert.Contains("count = 42", studio.Prompt.Text);
                studio.Prompt.Text = "Clarify the review";
                Click(studio, "Draft card");
                Assert.Contains("Clarify the review", studio.Message.Text);
                Assert.Contains("Done", studio.Message.Text);
            }
            finally { studio.Close(); }

            CheckStudioDrafts(window, board, runs, dialogs);
            var variants = new ExperimentWindow(window, board) { ShowActivated = false, Dialogs = dialogs };
            variants.Show();
            try
            {
                Click(variants, "Open in Studio");
                Assert.Contains("Start the variant", variants.Status.Text);
                Click(variants, "Merge winner…");
                Assert.Contains("Inspect", variants.Status.Text);
                Click(variants, "Inspect changes");
                Pump(() => variants.IsEnabled);
                Assert.Contains("Inspect", variants.Status.Text);
                foreach (var label in new[] { "Commit reviewed files…", "Retire…", "Merge winner…" })
                {
                    var before = dialogs.LastPrompt;
                    Click(variants, label);
                    Assert.NotEqual(before, dialogs.LastPrompt);
                }
                variants.Goal.Text = "Compare layouts";
                variants.Options.Text = "one";
                Click(variants, "Queue alternatives");
                Assert.Contains("two to five", variants.Status.Text);
                variants.Options.Text = "one\ntwo";
                Click(variants, "Queue alternatives");
                Pump(() => variants.IsEnabled);
                Assert.Equal(3, variants.Variants.Items.Count);
                Assert.Contains("Cards queued", variants.Status.Text);
            }
            finally { variants.Close(); }
        }
        finally { CompleteOnDispatcher(fixture.DisposeAsync()); }
    }

    private static void CheckStudioDrafts(Window owner, BoardViewModel board, RunSession runs, TestDialogs prompts)
    {
        StudioWindow Open()
        {
            var view = new StudioWindow(owner, board, runs) { ShowActivated = false, Dialogs = prompts };
            view.Show();
            view.UpdateLayout();
            return view;
        }

        var follow = Open();
        try
        {
            follow.FeedbackTab.IsSelected = true;
            follow.UpdateLayout();
            follow.Message.Text = "Clarify the review";
            Click(follow, "Request changes");
            Assert.True(follow.FollowUp);
            Assert.Contains("Clarify the review", board.Feedback);
        }
        finally { if (follow.IsVisible) follow.Close(); }

        var draft = Open();
        try
        {
            draft.LaunchTab.IsSelected = true;
            draft.UpdateLayout();
            Click(draft, "New task");
            Assert.True(draft.FeedbackTab.IsSelected);
            draft.Message.Text = "Cover missing rates";
            board.EditCommand.Execute(EditorMode.New);
            board.Editor.Title = "Existing task";
            board.Editor.Description = "First note";
            Click(draft, "New task");
            Assert.Contains("Reopen", draft.Notice.Text);
            CompleteOnDispatcher(board.KeepDraftCommand.ExecuteAsync(null));
            prompts.Answer = MessageBoxResult.No;
            Click(draft, "New task");
            Assert.Contains("Append", prompts.LastPrompt);
            Assert.False(board.Editing);
            prompts.Answer = MessageBoxResult.Yes;
            Click(draft, "New task");
            Assert.False(draft.IsVisible);
            Assert.Equal("Existing task", board.Editor.Title);
            Assert.Equal("First note\n\nCover missing rates", board.Editor.Description);
            CompleteOnDispatcher(board.DiscardTaskDraftCommand.ExecuteAsync(null));
        }
        finally
        {
            prompts.Answer = MessageBoxResult.No;
            if (draft.IsVisible) draft.Close();
        }
    }

    private static void CheckDrawing(Window window)
    {
        var canvas = new Canvas();
        window.Content = canvas;
        var drawing = new FeedbackDrawing(canvas);
        Assert.Null(drawing.Encode());
        var source = BitmapSource.Create(120, 80, 96, 96, PixelFormats.Bgra32, null, new byte[120 * 80 * 4], 480);
        Assert.StartsWith("0 pixels", StudioWindow.Difference(source, source));
        var pixels = new byte[120 * 80 * 4];
        pixels[3] = 255;
        var changed = BitmapSource.Create(120, 80, 96, 96, PixelFormats.Bgra32, null, pixels, 480);
        Assert.StartsWith("1 pixel changed", StudioWindow.Difference(source, changed));
        Assert.Equal("Size changed", StudioWindow.Difference(source, new CroppedBitmap(source, new Int32Rect(0, 0, 1, 1))));
        drawing.SetImage(source);
        window.UpdateLayout();
        foreach (var arrow in new[] { true, false })
        {
            drawing.Arrow = arrow;
            drawing.BeginMark(new Point(5, 5));
            drawing.Draw(new Point(5, 5));
            drawing.Draw(new Point(100, 50));
            drawing.EndMark();
            window.UpdateLayout();
            var mark = Assert.IsType<System.Windows.Shapes.Polyline>(canvas.Children[0]);
            Assert.Equal(5, mark.Points.Count);
            Assert.Equal(!arrow, mark.Points[0] == mark.Points.Last());
            using var stream = new MemoryStream(drawing.Encode()!);
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Assert.Equal(120, image.PixelWidth);
            Assert.Equal(80, image.PixelHeight);
            drawing.Undo();
            Assert.Empty(canvas.Children);
        }
        drawing.ResetImage();
        Assert.Null(drawing.Encode());
    }
}
