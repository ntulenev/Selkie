using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Selkie.App;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.App.Views;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    [Fact]
    public void PaletteRanksExactAndPrefixMatchesBeforeFuzzyMatches()
    {
        var labels = new[] { "General tools", "Project GT", "GT status", "GT", "Git", "Unrelated" };
        var rows = labels.Select(label => new PaletteEntry(label, "", () => { }));
        Assert.Equal(new[] { "GT", "GT status", "Project GT", "General tools", "Git" },
            CommandPalette.Rank(rows, "gt").Select(row => row.Label));
    }

    private static void CheckSidebarNavigation(MainWindow owner)
    {
        var prompts = Assert.IsType<TestDialogs>(owner.Dialogs);
        var sidebar = owner.Projects;
        var args = new RoutedEventArgs();
        sidebar.OpenTools(sidebar, args);
        Assert.Equal(typeof(ProjectTools), prompts.LastView);
        sidebar.OpenAgents(sidebar, args);
        Assert.Equal(typeof(AgentsWindow), prompts.LastView);
        sidebar.OpenDesigner(sidebar, args);
        Assert.Equal(typeof(DesignerWindow), prompts.LastView);
        foreach (var (label, view) in new[]
        {
            ("Memory", typeof(MemoryWindow)), ("Activity", typeof(ActivityWindow)),
            ("Git history", typeof(GitHistoryWindow)), ("Workspace", typeof(DeveloperWindow)),
            ("Run plan", typeof(PlanMonitor)), ("Run & preview", typeof(StudioWindow))
        })
        {
            var button = Descendants(sidebar).OfType<Button>().Single(row => Equals(row.Content, label));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(view, prompts.LastView);
        }
    }

    private static void CheckShortcuts(MainWindow owner, BoardViewModel board)
    {
        var prompts = Assert.IsType<TestDialogs>(owner.Dialogs);
        const ModifierKeys command = ModifierKeys.Control | ModifierKeys.Shift;
        Assert.False(owner.TryShortcut(Key.A, command, true));
        Assert.False(owner.TryShortcut(Key.X, ModifierKeys.None, false));
        Assert.True(owner.TryShortcut(Key.K, ModifierKeys.Control, true));
        owner.UpdateLayout();
        var palette = owner.Palette;
        Assert.True(palette.IsVisible);
        Assert.False(owner.TryShortcut(Key.N, ModifierKeys.Control, false));
        var entries = palette.Results.Items.Cast<PaletteEntry>().ToArray();
        Press(palette, Key.Escape);
        entries.Single(e => e.Label == "Save Develop layout").Invoke();
        var width = board.Workspace.SidebarWidth;
        board.Workspace.SidebarWidth += 10;
        Assert.True(owner.TryShortcut(Key.K, ModifierKeys.Control, false));
        Assert.Equal("Save Develop layout", ((PaletteEntry)palette.Results.Items[0]).Label);
        palette.Query.Text = "gthst";
        Assert.Contains(palette.Results.Items.Cast<PaletteEntry>(), row => row.Label == "Git history");
        palette.Query.Clear();
        var restore = palette.Results.Items.Cast<PaletteEntry>().Single(e => e.Label == "Restore Develop layout");
        Press(palette, Key.Escape);
        restore.Invoke();
        Assert.Equal(width, board.Workspace.SidebarWidth);
        entries.Single(e => e.Label == "Git checkpoints").Invoke();
        Assert.Equal(typeof(CheckpointsWindow), prompts.LastView);
        foreach (var (key, type) in new[]
        {
            (Key.R, typeof(PlanMonitor)), (Key.A, typeof(SurveyWindow)), (Key.P, typeof(DeveloperWindow)),
            (Key.M, typeof(MemoryWindow)), (Key.T, typeof(ActivityWindow))
        })
        {
            Assert.True(owner.TryShortcut(key, command, false));
            Assert.Equal(type, prompts.LastView);
        }
        Assert.True(owner.TryShortcut(Key.C, command, false));
        Assert.Equal(typeof(IdeaWindow), prompts.LastView);
        Assert.True(owner.TryShortcut(Key.I, ModifierKeys.Control, false));
        Assert.Equal(typeof(IdeaWindow), prompts.LastView);
        if (board.HasTask)
        {
            Assert.True(owner.TryShortcut(Key.F11, ModifierKeys.None, false));
            Assert.Equal(typeof(TaskReader), prompts.LastView);
        }
        board.Workspace.QuickKeys["B"] = "Project chat";
        Assert.True(owner.TryShortcut(Key.B, ModifierKeys.Control | ModifierKeys.Alt, false));
        Assert.Equal(typeof(IdeaWindow), prompts.LastView);
        board.Workspace.QuickKeys["B"] = "Missing action";
        Assert.False(owner.TryShortcut(Key.B, ModifierKeys.Control | ModifierKeys.Alt, false));
        board.Workspace.QuickKeys.Remove("B");
        Assert.True(owner.TryShortcut(Key.G, command, false));
        Assert.True(owner.TryShortcut(Key.F5, ModifierKeys.None, false));
        Assert.Equal(typeof(StudioWindow), prompts.LastView);
        board.Workspace.QuickKeys["B"] = "Memory";
        Assert.True(owner.TryShortcut(Key.B, ModifierKeys.Control | ModifierKeys.Alt, false));
        Assert.Equal(typeof(MemoryWindow), prompts.LastView);
        board.Workspace.QuickKeys.Remove("B");
        Assert.True(owner.TryShortcut(Key.N, ModifierKeys.Control, false));
        Assert.True(board.Editing);
        Assert.False(owner.TryShortcut(Key.K, ModifierKeys.Control, true));
        CompleteOnDispatcher(board.KeepDraftCommand.ExecuteAsync(null));
        Assert.True(owner.TryShortcut(Key.N, command, false));
        Assert.True(board.Editing);
        board.CancelCommand.Execute(null);
        Assert.True(owner.TryShortcut(Key.D1, ModifierKeys.Control, false));
    }

    private static void CheckRepositoryDialogs(Window owner, BoardViewModel screen, Board board, TestDialogs prompts, string root)
    {
        var path = RepositoryPath.NewChild(root, "Review");
        var project = new Project("Review", path);
        CompleteOnDispatcher(board.CreateProjectAsync(project, null, default));
        board.Save(new WorkItem(project.Id, "Initial draft"));
        screen.RefreshIfChanged();
        screen.ChooseCommand.Execute(project);
        CheckWorkspaceViews(owner, screen, prompts, path.Value);
        var points = new CheckpointsWindow(owner, screen) { ShowActivated = false, Dialogs = prompts };
        points.Show();
        Pump(() => points.Notice.Text.Length > 0);
        Assert.Contains("current branch main", points.Notice.Text);
        Assert.Equal(points.SourceHash.Text, points.TargetHash.Text);
        Click(points, "Test together…");
        Assert.Contains("Merge", prompts.LastPrompt);
        Click(points, "Restore…");
        Assert.Contains("Switch", prompts.LastPrompt);
        Click(points, "Compare");
        Pump(() => points.Changes.Text.Length > 0);
        Assert.Equal("No differences.", points.Changes.Text);
        points.Close();

        var tools = new ProjectTools(owner, screen, new ExampleEnvironment()) { ShowActivated = false, Dialogs = prompts };
        tools.Show();
        Pump(() => tools.Run.IsEnabled);
        foreach (var section in Descendants(tools).OfType<Expander>().ToArray()) section.IsExpanded = true;
        tools.UpdateLayout();
        Assert.Contains("done", tools.Progress.Text);
        tools.Backlog.SelectedIndex = 0;
        tools.Route.Text = "Prototype";
        Click(tools, "Apply to selection");
        Pump(() => tools.Status.Text.StartsWith("Updated"));
        Click(tools, "Verify…");
        Assert.Contains("Preview", tools.ReleaseStatus.Text);
        Click(tools, "Preview");
        Pump(() => tools.Calculate.IsEnabled);
        Assert.True(tools.Create.IsEnabled, tools.ReleaseText.Text);
        Click(tools, "Create local tag");
        Assert.Contains("Create local tag", prompts.LastPrompt);
        Click(tools, "Create branch…");
        Assert.Contains("release/", prompts.LastPrompt);
        Click(tools, "Use existing tag at HEAD");
        Pump(() => tools.ReleaseText.Text.StartsWith("Selected"));
        Assert.False(tools.Create.IsEnabled);
        Assert.False(string.IsNullOrEmpty(tools.Report.Text));
        tools.Close();
    }

    private static void CheckWorkspaceViews(Window owner, BoardViewModel board, TestDialogs prompts, string root)
    {
        CheckTerminals(owner, board, prompts, root);
        var daily = new DailyWindow(owner, board) { ShowActivated = false, Dialogs = prompts };
        daily.Show();
        Pump(() => daily.Usage.Text != "Calculating…");
        Assert.Contains("MiB", daily.Usage.Text);
        daily.Letter.Text = "4";
        Click(daily, "Assign");
        Assert.Contains("Choose", daily.Bindings.Text);
        daily.Letter.Text = "x";
        Click(daily, "Assign");
        Assert.Contains("Ctrl+Alt+X", daily.Bindings.Text);
        Click(daily, "Remove");
        Assert.DoesNotContain("Ctrl+Alt+X", daily.Bindings.Text);
        Click(daily, "Scan outputs");
        Pump(() => daily.IsEnabled);
        Assert.DoesNotContain("Checking Git", daily.StorageStatus.Text);
        Click(daily, "Recycle selected…");
        daily.Close();

        var survey = new SurveyWindow(owner, board) { ShowActivated = false, Dialogs = prompts };
        survey.Show();
        Pump(() => survey.Scan.IsEnabled);
        Assert.NotEmpty(survey.Notice.Text);
        prompts.Path = Path.Combine(root, "Program.cs");
        Click(survey, "File symbols…");
        Assert.Contains("symbols", survey.Notice.Text);
        survey.Report.Text = new string('x', 5000);
        Click(survey, "Review in memory…");
        Assert.Contains("shorter", survey.Notice.Text);
        prompts.Path = null;
        survey.Close();
    }

    private static void CheckReviewConfirmations(TaskReader reader, BoardViewModel board)
    {
        var prompts = Assert.IsType<TestDialogs>(reader.Dialogs);
        prompts.Answer = MessageBoxResult.No;
        var actions = Descendants(reader).OfType<Button>().Where(b => b.Tag is string).ToArray();
        foreach (var tag in new[] { "Merge", "MergeAndAccept", "Commit", "Push", "Cleanup", "CreatePull", "CommitSelected" })
        {
            var button = actions.SingleOrDefault(b => Equals(tag, b.Tag));
            if (button == null) continue;
            var old = prompts.LastPrompt;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.NotEqual(old, prompts.LastPrompt);
            Assert.False(board.GitCommand.IsRunning);
        }
        board.Files[0].Included = false;
        actions.Single(b => Equals("CommitSelected", b.Tag)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("Check at least one", board.GitStatus);
        board.Files[0].Included = true;
        Assert.Contains(actions, b => Equals("Merge", b.Tag));
    }

    private static void CheckTerminals(Window owner, BoardViewModel board, TestDialogs prompts, string root)
    {
        var terminal = new ShellWindow(owner, root) { ShowActivated = false };
        terminal.Show();
        try
        {
            var tab = Assert.IsType<TabItem>(terminal.Terminals.SelectedItem);
            terminal.Line.Text = "Write-Output (19 + 26)";
            Click(terminal, "Send");
            Pump(() => ((TextBox)tab.Content).Text.Contains("45"));
            Click(terminal, "New tab");
            Assert.Equal(2, terminal.Terminals.Items.Count);
            Click(terminal, "Stop and close tab");
            Assert.Same(tab, Assert.Single(terminal.Terminals.Items.Cast<TabItem>()));
        }
        finally { terminal.Close(); }

        var developer = new DeveloperWindow(owner, board) { ShowActivated = false, Dialogs = prompts };
        developer.Show();
        try
        {
            developer.Filter.Text = "PowerShell command";
            Click(developer, "Open selection");
            developer.UpdateLayout();
            var tab = Assert.IsType<TabItem>(developer.Tabs.SelectedItem);
            var boxes = ((DockPanel)tab.Content).Children.OfType<TextBox>().ToList();
            var input = boxes.Single(b => !b.IsReadOnly);
            var output = boxes.Single(b => b.IsReadOnly);
            Click(developer, "Run on host");
            input.Text = "Write-Output (18 + 24)";
            Click(developer, "Run on host");
            Pump(() => output.Text.Contains("Exit 0"));
            Assert.Contains("42", output.Text);
            Click(developer, "Close tab");
            developer.Filter.Text = "Preview localhost";
            Click(developer, "Open selection");
            developer.UpdateLayout();
            var browser = Assert.IsType<TabItem>(developer.Tabs.SelectedItem);
            var address = ((DockPanel)browser.Content).Children.OfType<TextBox>().Single();
            address.Text = "https://example.invalid";
            Click(developer, "Load local preview");
            Assert.Contains("loopback", prompts.LastPrompt);
            Click(developer, "Close tab");
        }
        finally { developer.Close(); }
    }

    private static void CheckInspector(StudioWindow studio, TestDialogs prompts)
    {
        Pump(() => studio.Collection.SelectedIndex == 0);
        prompts.Answer = MessageBoxResult.No;
        var originalSize = studio.RenderSize;
        studio.Width = 960;
        studio.Height = 600;
        studio.UpdateLayout();
        Assert.True(studio.RequestBody.ActualHeight >= 130);
        Assert.True(studio.RequestBody.TranslatePoint(new Point(), studio.RequestFields).Y + 100 <=
            studio.RequestFields.ActualHeight);
        Render(studio, "compact-inspector");
        studio.RequestFields.ScrollToEnd();
        studio.UpdateLayout();
        Assert.True(studio.Expected.ActualHeight >= 30);
        Assert.True(studio.Expected.TranslatePoint(new Point(), studio.RequestFields).Y +
            studio.Expected.ActualHeight <= studio.RequestFields.ActualHeight + 1);
        studio.RequestFields.ScrollToTop();
        studio.RequestBody.Text = studio.RequestBody.Text.Replace("GBP", "EUR");
        studio.Bearer.Password = "temporary-test-token";
        Click(studio, "Send");
        Assert.Contains("MCP call", prompts.LastPrompt);
        Assert.Contains("EUR", prompts.LastPrompt);
        Assert.DoesNotContain(studio.Bearer.Password, prompts.LastPrompt);
        studio.Bearer.Clear();
        studio.Width = originalSize.Width;
        studio.Height = originalSize.Height;
        studio.TestSettings.IsExpanded = true;
        studio.UpdateLayout();
        studio.WatchRuntime.IsChecked = true;
        Click(studio, "Arm for project tests");
        Assert.Contains("Start services", studio.RequestResult.Text);
        studio.WatchRuntime.IsChecked = false;
        Click(studio, "Test saved assertions");
        Assert.Contains("publicationDate", prompts.LastPrompt);
        prompts.Answer = MessageBoxResult.Yes;
        Click(studio, "Arm for project tests");
        Assert.Contains("1 armed", studio.SuiteState.Text);
        Click(studio, "Disarm");
        Assert.Equal("Off", studio.SuiteState.Text);
        prompts.Answer = MessageBoxResult.No;
        studio.RequestMethod.SelectedValue = "GET";
        studio.RequestBody.Clear();
        studio.RequestUrl.Text = "invalid";
        Click(studio, "Send");
        Pump(() => studio.SendButton.IsEnabled);
        Assert.StartsWith("Request finished", studio.Notice.Text);
        Click(studio, "Fix with Codex…");
        Assert.Contains("GET invalid", studio.Message.Text);
        studio.Message.Clear();
    }

    private static void CheckKits(StudioWindow studio, string root)
    {
        studio.KitName.Clear();
        Click(studio, "Save template");
        Assert.Contains("Name", studio.Notice.Text);
        studio.KitName.Text = "Disposable starter";
        Click(studio, "Save template");
        Pump(() => studio.Notice.Text.StartsWith("Template saved"));
        Click(studio, "Remove saved");
        Assert.NotEqual("Disposable starter", studio.KitName.Text);
        studio.KitFolder.Text = "starter-demo";
        var path = Path.Combine(root, studio.KitFolder.Text, studio.KitFile.Text);
        Click(studio, "Create files and prepare run");
        Assert.True(File.Exists(path), studio.Notice.Text);
        Assert.True(studio.LaunchTab.IsSelected);
    }

    private static void CheckStudioActions(StudioWindow studio, RunSession runs, TestDialogs prompts, string root)
    {
        void Show(TabItem tab)
        {
            tab.IsSelected = true;
            studio.UpdateLayout();
        }
        Show(studio.BrowserTab);
        Click(studio, "Pick element");
        Assert.Contains("preview", studio.Notice.Text);
        Click(studio, "Layout");
        Assert.Contains("preview", studio.Notice.Text);
        Click(studio, "Capture");
        Assert.Contains("preview", studio.Notice.Text);
        Click(studio, "⛶");
        Assert.False(studio.Header.IsVisible);
        Assert.True(studio.HandleStudioKey(Key.Escape, ModifierKeys.None));
        Assert.True(studio.Header.IsVisible);
        Show(studio.ExplorerTab);
        Click(studio, "Edit file");
        Pump(() => prompts.LastView == typeof(SourceWindow));
        studio.SourceCode.SelectAll();
        Click(studio, "Explain selection");
        Assert.Contains("Program.cs", studio.Message.Text);
        Show(studio.ExplorerTab);
        studio.SourceCode.Select(0, 0);
        Click(studio, "Modify selection");
        Assert.Contains("Select", studio.Notice.Text);
        Show(studio.FeedbackTab);
        studio.Message.Clear();
        Click(studio, "New task");
        Assert.Contains("Describe", studio.Notice.Text);
        Click(studio, "Arrow");
        Assert.Contains("arrow", studio.Notice.Text);
        Click(studio, "Rectangle");
        Click(studio, "Undo");
        Click(studio, "Compare");
        Assert.Contains("Capture", studio.Notice.Text);
        Click(studio, "Remove image");

        Show(studio.QaTab);
        Click(studio, "Review with AI");
        Assert.Contains("scenario", studio.Notice.Text);
        Click(studio, "Draft scenario with AI");
        Assert.Contains("Draft an acceptance scenario", studio.Message.Text);
        studio.Message.Clear();
        Show(studio.QaTab);
        studio.Scenario.Text = "unknown";
        Click(studio, "Save scenario");
        Assert.DoesNotContain("Scenario saved", studio.Notice.Text);
        studio.Scenario.Text = "exists main";
        Click(studio, "Save scenario");
        Pump(() => studio.Notice.Text.StartsWith("Scenario saved"));
        Click(studio, "Run checks");
        Assert.Contains("preview", studio.Notice.Text);
        Show(studio.LaunchTab);
        studio.Label.Text = "Offline fixture";
        studio.Command.Text = "'error: fixture'; Start-Sleep -Seconds 40";
        studio.Folder.Text = ".";
        studio.SecretKey.Clear();
        studio.Depends.Clear();
        studio.StopCommand.Clear();
        studio.Grouped.IsChecked = true;
        studio.PreviewOnRun.IsChecked = false;
        Descendants(studio).OfType<Expander>().Single(e => Equals(e.Header, "Environment and stop command")).IsExpanded = true;
        studio.UpdateLayout();
        Click(studio, "Choose free port");
        Assert.StartsWith("http://127.0.0.1:", studio.Endpoint.Text);
        Assert.NotEmpty(studio.Variables.Text);
        Click(studio, "Run + check");
        Assert.Contains("Restart Offline fixture", prompts.LastPrompt);
        studio.Endpoint.Clear();
        Click(studio, "Run + check");
        Assert.Contains("loopback", studio.Notice.Text);
        Click(studio, "Save profile");
        Pump(() => studio.Notice.Text.StartsWith("Profile saved"));
        studio.Automatic.IsChecked = true;
        studio.Automatic.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Assert.False(studio.Automatic.IsChecked);
        studio.StartButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Null(runs.Find(root, "Offline fixture"));
        Show(studio.ServicesTab);
        Click(studio, "Launch prototype…");
        Assert.Contains("Offline fixture", prompts.LastPrompt);
        Click(studio, "Restore dependencies…");
        Click(studio, "Prepare profiles…");
        Click(studio, "Diagnose");
        Assert.Contains("No recognized", studio.Notice.Text);

        prompts.Answer = MessageBoxResult.Yes;
        try
        {
            Click(studio, "Start environment");
            Pump(() => studio.Pages.IsEnabled);
            Assert.Contains("startup complete", studio.Notice.Text);
            Click(studio, "Restart all");
            Pump(() => studio.Pages.IsEnabled);
            var active = runs.Find(root, "Offline fixture");
            Assert.NotNull(active);
            Pump(() => active.Output.Contains("fixture"));
            Click(studio, "Restart failed");
            Pump(() => studio.Pages.IsEnabled);
            Show(studio.LaunchTab);
            Pump(() => studio.Output.Text.Contains("fixture"));
            Assert.False(studio.StartButton.IsVisible);
            Assert.True(studio.StopButton.IsVisible);
            Assert.True(studio.RestartButton.IsVisible);
            Assert.True(studio.Diagnostics.IsVisible);
            Click(studio, "Next exception");
            Assert.Contains("error", studio.Output.SelectedText);
            Click(studio, "Explain error");
            Assert.Contains("fixture", studio.Message.Text);
            studio.Message.Clear();
            Show(studio.ServicesTab);
            Click(studio, "Stop environment");
            Pump(() => studio.Pages.IsEnabled);
            Assert.Equal("Environment stopped.", studio.Notice.Text);
            Assert.False(active.Running);
            Show(studio.LaunchTab);
            Click(studio, "Remove saved");
            Show(studio.ExplorerTab);
        }
        finally
        {
            prompts.Answer = MessageBoxResult.No;
            CompleteOnDispatcher(runs.StopAll());
        }
    }
}
