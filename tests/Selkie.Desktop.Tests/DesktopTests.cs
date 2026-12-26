using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.App;
using Selkie.Abstractions;
using Selkie.App.Views;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    [Theory]
    [InlineData("https://localhost:5000/", true)]
    [InlineData("http://127.0.0.1:4000/", true)]
    [InlineData("file:///C:/", false)]
    [InlineData("http://localhost.example.com/", false)]
    [InlineData("https://user@localhost/", false)]
    public void PreviewRestrictsNavigation(string address, bool expected) =>
        Assert.Equal(expected, Selkie.App.Views.DeveloperWindow.Local(address));

    [Fact]
    public async Task ChecksToolsInTemporaryFolderWithoutStartingATurn()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-preflight-");
        try
        {
            var probe = new LocalEnvironment(Options.Create(new Selkie.Codex.CodexOptions
                { Executable = Path.Combine(folder.FullName, "missing.exe") }));
            var project = new Project("Empty", new RepositoryPath(folder.FullName)) { VerifyTests = true };
            var results = await probe.InspectAsync(project, CancellationToken.None);
            Assert.Contains(results, r => r.Name == "Git" && r.Blocks);
            Assert.Contains(results, r => r.Name == "Codex" && r.Blocks);
            Assert.Contains(results, r => r.Name == ".NET SDK" && !r.Blocks);
            Assert.Empty(folder.GetFiles(".selkie-probe-*"));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                probe.InspectAsync(project, new CancellationToken(true)));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void RoundTripsOnlyAnIsolatedTemporaryCredential()
    {
        var store = new WindowsCredentials();
        var key = Guid.NewGuid();
        Assert.Null(store.Read(key));
        try
        {
            store.Store(key, "sample α");
            Assert.Equal("sample α", store.Read(key));
            store.Store(key, "replacement");
            Assert.Equal("replacement", store.Read(key));
        }
        finally { store.Forget(key); }
        Assert.Null(store.Read(key));
    }

    [Fact]
    public async Task RestoresBoardAndPreferencesOnlyAtStartupAndKeepsSafetyCopy()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var service = new WorkspaceArchive(options, journal);
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            library.Data.RetentionDays = 30;
            await library.SaveAsync();
            var store = new SqliteStore(options);
            var project = new Project("Backup", new RepositoryPath(folder.FullName));
            store.Save(project);
            var task = new WorkItem(project.Id, "Restore").WithWorkflow(library.Data.VisualWorkflows.First());
            store.Save([task]);
            var backup = Path.Combine(folder.FullName, "snapshot.zip");
            service.Rotate(1);
            var daily = folder.GetDirectories("Daily").Single();
            var today = Assert.Single(daily.GetFiles("*.zip"));
            File.Copy(today.FullName, Path.Combine(daily.FullName, "board.db-20000101.zip"));
            File.WriteAllText(Path.Combine(daily.FullName, "manual.zip"), "keep");
            service.Rotate(1);
            Assert.Single(daily.GetFiles("board.db-*.zip"));
            Assert.True(File.Exists(Path.Combine(daily.FullName, "manual.zip")));
            service.Backup(backup);
            store.Delete(task);
            library.Data.RetentionDays = 0;
            await library.SaveAsync();
            Assert.False(service.Stage(backup, preview =>
            {
                Assert.Equal(new RestorePreview(1, 0, 0, 0), preview);
                return false;
            }));
            Assert.False(service.Pending);
            Assert.True(service.Stage(backup, _ => true));
            var other = Path.Combine(folder.FullName, "empty.zip");
            service.Backup(other);
            Assert.False(service.Stage(other, _ => false));
            Assert.True(service.Pending);
            Assert.Empty(store.Tasks());
            service.Cancel();
            Assert.False(service.Pending);
            var invalid = Path.Combine(folder.FullName, "bad.zip");
            using (var zip = System.IO.Compression.ZipFile.Open(invalid, System.IO.Compression.ZipArchiveMode.Create))
                zip.CreateEntry("../escape");
            Assert.Throws<InvalidDataException>(() => service.Stage(invalid, _ => true));
            Assert.False(service.Pending);
            service.Stage(backup, _ => true);
            Assert.False(service.Stage(other, _ => false));
            service.ApplyPending();
            Assert.False(service.Pending);
            Assert.Equal(task.Workflow, Assert.Single(store.Tasks()).Workflow);
            Assert.Equal(30, new WorkspaceLibrary(options, new AttachmentStore(options)).Data.RetentionDays);
            Assert.Single(folder.GetFiles("before-restore-*.zip"));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void DiagnosticExportOmitsExceptionMessagesAndLogArguments()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            using var journal = new DiagnosticJournal(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "test.db") }));
            var logger = journal.CreateLogger("Board");
            logger.LogWarning(new IOException("sensitive path"), "User typed {Text}", "secret");
            var archive = Path.Combine(folder.FullName, "logs.zip");
            journal.Export(archive);
            using var zip = System.IO.Compression.ZipFile.OpenRead(archive);
            using var reader = new StreamReader(Assert.Single(zip.Entries).Open());
            var report = reader.ReadToEnd();
            Assert.Contains("IOException", report);
            Assert.DoesNotContain("sensitive", report);
            Assert.DoesNotContain("secret", report);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task BoardWorkerRunsBlockingCallsOffTheCallingThread()
    {
        var worker = new BoardWorker();
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var pending = worker.RunAsync(() =>
        {
            started.SetResult(Environment.CurrentManagedThreadId);
            return release.Wait(TimeSpan.FromSeconds(10));
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(pending.IsCompleted);
        release.Set();
        Assert.True(await pending);
    }

    [Fact]
    public void LimitsPreviewsToRegularFilesInTheSelectedCheckout()
    {
        var root = Directory.CreateTempSubdirectory("preview-");
        try
        {
            var file = Path.Combine(root.FullName, "a b.cs");
            File.WriteAllText(file, "sample");
            Assert.Equal(file, LocalReference.Resolve(root.FullName, "a%20b.cs#L12"));
            Assert.Equal((file, "sample"), LocalReference.Read(root.FullName, "a%20b.cs#L12", default));
            Assert.Throws<OperationCanceledException>(() =>
                LocalReference.Read(root.FullName, "a b.cs", new CancellationToken(true)));
            File.WriteAllBytes(file, new byte[1024 * 1024 + 1]);
            Assert.Throws<IOException>(() => LocalReference.Read(root.FullName, "a b.cs", default));
            Assert.Throws<InvalidOperationException>(() => ExternalEditor.Validate(file));
            Assert.Throws<InvalidOperationException>(() => ExternalEditor.Validate("Code.exe"));
            var literal = Path.Combine(root.FullName, "a#2.cs");
            File.WriteAllText(literal, "literal");
            Assert.Equal(literal, LocalReference.ResolveFile(root.FullName, "a#2.cs"));
            Assert.Throws<IOException>(() => LocalReference.Resolve(root.FullName, "../file.txt"));
            Assert.Throws<IOException>(() => LocalReference.Resolve(root.FullName, @"\\host\share\file.txt"));
            Assert.Throws<IOException>(() => LocalReference.Resolve(root.FullName, "a b.cs:stream"));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task RendersBoardAndExercisesBoundActions()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                ExerciseViews();
                completion.SetResult();
            }
            catch (Exception error) { completion.SetException(error); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var minutes = Environment.GetEnvironmentVariable("SELKIE_HISTORY_FIXTURES") == null ? 6 : 12;
        if (Environment.GetEnvironmentVariable("SELKIE_UI_LAB") == "1") minutes = 15;
        await completion.Task.WaitAsync(TimeSpan.FromMinutes(minutes));
    }

    private static void ExerciseViews()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var app = new Selkie.App.App();
        app.InitializeComponent();
        var directory = Directory.CreateTempSubdirectory("selkie-ui-");
        using var logs = new LoggerFactory();
        var sample = new SampleWorkspace();
        var store = new SqliteStore(Options.Create(new StorageOptions
        {
            FilePath = Path.Combine(directory.FullName, "sample.db")
        }));
        var board = TestBoard.Create(store, sample, logs.CreateLogger<Board>(), sample,
            new GitWorkspace(), new StackVerifier());
        var settings = Options.Create(new StorageOptions { FilePath = Path.Combine(directory.FullName, "sample.db") });
        File.WriteAllText(Path.ChangeExtension(settings.Value.FilePath, ".workspace.json"), "{bad");
        var library = new WorkspaceLibrary(settings, new AttachmentStore(settings));
        Assert.Equal(Assert.Single(directory.GetFiles("*.invalid")).FullName, library.RecoveryFile);
        if (Environment.GetEnvironmentVariable("SELKIE_UI_LAB") == "1")
        {
            try
            {
                var path = RepositoryPath.NewChild(directory.FullName, "Northwind");
                var setup = new ProjectSetup { Goal = "Display daily store totals in a selected currency." };
                var project = new Project("Northwind", path)
                {
                    Policy = new ExecutionPolicy { Starter = setup, Languages = new() { Main = setup.Profile() } }
                };
                CompleteOnDispatcher(board.CreateProjectAsync(project, null, default));
                library.Data.LastProject = project.Id;
                var lab = new BoardViewModel(board, sample, sample, library, sample);
                var shell = new MainWindow(lab, new RunSession(new LocalRunFactory(new WindowsCredentials())))
                {
                    Title = "Selkie · isolated prototype lab", HistoryReader = new GitWorkspace(),
                    Width = 1190, Height = 750, WindowStartupLocation = WindowStartupLocation.CenterScreen
                };
                app.MainWindow = shell;
                app.Run(shell);
            }
            finally
            {
                CompleteOnDispatcher(board.DisposeAsync().AsTask());
                foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
                directory.Delete(true);
            }
            return;
        }
        var screen = new BoardViewModel(board, sample, sample, library, sample);
        var launches = new RunSession(new LocalRunFactory(new WindowsCredentials()));
        using var journal = new DiagnosticJournal(settings);
        var window = new MainWindow(screen, launches)
        {
            Dialogs = new TestDialogs(), Probe = new ExampleEnvironment(), HistoryReader = new GitWorkspace(),
            Archive = new WorkspaceArchive(settings, journal),
            WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
            ShowInTaskbar = false, ShowActivated = false,
            Width = 1320, Height = 824
        };
        try
        {
            app.MainWindow = window;
            window.Show();
            CheckStartupNotices(app, library.RecoveryFile!);
            CheckPromptShortcuts(window);
            CheckDesktopLifetime(screen, directory.FullName);
            ExerciseReviewActions(window);
            CheckPlanControls(window, directory.FullName);
            CheckWorkIndicator(window);
            CheckVirtualBoard(window);
            Assert.Equal(1024, Assert.IsAssignableFrom<BitmapSource>(window.HeaderLogo.Source).PixelWidth);
            Assert.Contains("selkie.png", window.HeaderLogo.Source.ToString());
            Assert.Contains("selkie-shell.ico", window.Icon.ToString());
            using var trayIcon = DesktopTray.LoadIcon();
            Assert.True(trayIcon.Width >= 16);
            using (var glyph = trayIcon.ToBitmap())
            {
                var tile = glyph.GetPixel(glyph.Width / 8, glyph.Height / 2);
                var ink = glyph.GetPixel(glyph.Width / 2, glyph.Height / 2);
                Assert.True(tile.G > 180 && tile.B > 180 && ink.G < 75 && ink.B < 90);
            }
            var appIcon = Application.GetResourceStream(
                new Uri("/Selkie.App;component/Assets/selkie.ico", UriKind.Relative));
            using (var stream = appIcon.Stream)
            {
                var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Assert.Equal(new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 },
                    decoder.Frames.Select(f => f.PixelWidth));
            }
            var version = typeof(MainWindow).Assembly.GetName().Version!;
            Assert.Equal($"v{version.Major}.{version.Minor}.{version.Build}", window.VersionLabel.Text);
            Render(window, "welcome");
            journal.Record("App", "Starting");
            var prompts = new TestDialogs();
            var tools = new DataWindow(window, screen, new WorkspaceArchive(settings, journal))
            {
                Dialogs = prompts,
                WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
                ShowActivated = false
            };
            tools.Show();
            Render(tools, "data");
            Assert.Equal(0, tools.Retention.SelectedIndex);
            CheckWorkspaceFiles(tools, prompts, directory.FullName);
            tools.Close();
            var agents = screen.EditAgents();
            var dialog = new AgentsWindow(window, agents)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
                ShowActivated = false
            };
            dialog.Show();
            Render(dialog, "agents");
            Assert.Equal(0, ((ScrollViewer)dialog.FindName("Viewport")).ScrollableWidth);
            Assert.All(Descendants(dialog).OfType<ComboBox>(), picker => Assert.NotNull(picker.SelectedItem));
            agents.CopyProfileCommand.Execute(null);
            agents.Profile.Label = "Custom";
            agents.Profile.Instructions = "Inspect logs";
            agents.CopyFlowCommand.Execute(null);
            agents.Flow.Developer = agents.Profile;
            agents.Flow.Turns = "0";
            Assert.False(CompleteOnDispatcher(agents.SaveAsync()));
            agents.Flow.Turns = "12";
            Assert.True(CompleteOnDispatcher(agents.SaveAsync()), agents.Error);
            Assert.Equal("Custom", new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.Agents.Workflows.Last().Developer.Name);
            dialog.Close();
            var designer = new DesignerWindow(window, screen)
            {
                Dialogs = prompts,
                WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
                ShowActivated = false
            };
            designer.Show();
            Render(designer, "designer");
            Assert.Equal(10, Descendants(designer).OfType<GraphTile>().Count());
            var validate = Descendants(designer).OfType<Button>().Single(b => Equals(b.Content, "Validate"));
            validate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.StartsWith("Valid workflow", designer.Status.Text);
            CheckDesigner(designer, prompts, directory.FullName);
            designer.Close();
            CheckGraphLinks(screen.Design());
            var draft = screen.Design();
            draft.Name = "Independent copy";
            CompleteOnDispatcher(draft.SaveAsync(true));
            Assert.Equal(draft.Snapshot(), new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.VisualWorkflows.Last());
            draft.Remove(draft.Nodes.First().Id);
            Assert.Throws<ArgumentException>(() => CompleteOnDispatcher(draft.SaveAsync(false)));
            CompleteOnDispatcher(draft.DeleteAsync());
            CheckTitleBar(window);
            var side = Descendants(window).OfType<ProjectSidebar>().Single();
            var handle = Descendants(window).OfType<System.Windows.Controls.Primitives.Thumb>()
                .Single(t => Equals(t.ToolTip, "Resize projects"));
            var width = side.Width;
            handle.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(40, 0)
                { RoutedEvent = System.Windows.Controls.Primitives.Thumb.DragDeltaEvent });
            handle.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(40, 0, false)
                { RoutedEvent = System.Windows.Controls.Primitives.Thumb.DragCompletedEvent });
            CompleteOnDispatcher(screen.SaveLayoutAsync());
            Assert.Equal(width + 40, new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.SidebarWidth);
            var settingsMenu = side.Settings.ContextMenu!;
            side.Settings.OpenMenu();
            Assert.True(settingsMenu.IsOpen);
            Assert.Same(screen, settingsMenu.DataContext);
            var reset = Assert.Single(settingsMenu.Items.OfType<MenuItem>(), b => Equals(b.Header, "Reset layout"));
            reset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            settingsMenu.IsOpen = false;
            Assert.Equal(width, side.Width);
            screen.EditCommand.Execute(EditorMode.Add);
            screen.BrowseCommand.Execute(null);
            window.UpdateLayout();
            var agentSettings = Assert.Single(Descendants(window).OfType<Expander>(),
                group => group.IsVisible && Equals(group.Header, "Agents, limits and integrations"));
            Assert.False(agentSettings.IsExpanded);
            agentSettings.IsExpanded = true;
            window.UpdateLayout();
            var pickers = Descendants(window).OfType<ComboBox>().Where(c => c.IsVisible).ToList();
            Assert.Equal(8, pickers.Count);
            var language = Assert.Single(pickers, c =>
                System.Windows.Automation.AutomationProperties.GetName(c) == "Main language");
            Assert.Equal(".NET", language.SelectedValue);
            language.SelectedValue = "Java";
            Assert.Equal("Maven", screen.Editor.Languages.Main.Preset);
            var originalCheckout = screen.Editor.Path;
            var sampleRoot = directory.CreateSubdirectory("example");
            File.WriteAllText(Path.Combine(sampleRoot.CreateSubdirectory("api").FullName, "pom.xml"), "<project/>");
            File.WriteAllText(Path.Combine(sampleRoot.CreateSubdirectory("web").FullName, "package.json"), "{}");
            File.WriteAllText(Path.Combine(sampleRoot.FullName, "web", "pnpm-lock.yaml"), "");
            screen.Editor.Path = sampleRoot.FullName;
            screen.Editor.Languages = new LanguagePlan
            {
                Main = screen.Editor.Languages.Main with { Folder = "api" },
                Additional = [LanguageCatalog.Presets.Single(p => p.Preset == "pnpm") with
                    { Folder = "web", DependsOn = "api" }],
                AffectedOnly = true
            };
            var profiles = new LanguageWindow(window, screen.Editor) { Dialogs = prompts };
            profiles.Show();
            Render(profiles, "profiles");
            Assert.Equal(2, profiles.Components.Items.Count);
            profiles.Components.SelectedIndex = 1;
            Assert.Equal("pnpm.cmd test", profiles.Test.Text);
            Assert.Equal("api", profiles.Depends.Text);
            CheckProfiles(profiles, prompts, directory.FullName);
            profiles.Close();
            screen.Editor.Path = originalCheckout;
            screen.Editor.Languages = new LanguagePlan();
            Assert.Equal(".NET", language.SelectedValue);
            pickers.Remove(language);
            Assert.Contains(pickers, c => System.Windows.Automation.AutomationProperties.GetName(c) ==
                "Verification preset");
            Assert.Contains(pickers, c => System.Windows.Automation.AutomationProperties.GetName(c) ==
                "Stop after inactivity");
            pickers[0].IsDropDownOpen = true;
            window.UpdateLayout();
            Assert.True(pickers[0].IsDropDownOpen);
            pickers[0].IsDropDownOpen = false;
            pickers[0].SelectedIndex = 1;
            pickers[1].SelectedIndex = 2;
            agentSettings.IsExpanded = false;
            screen.Editor.Instructions = "Keep changes focused. Run the affected tests before review.";
            screen.Editor.UseWorktrees = true;
            screen.Editor.BranchPattern = "feature/{task-id}-{title}";
            var source = Assert.Single(Descendants(window).OfType<ListBox>(), b => b.IsVisible &&
                System.Windows.Automation.AutomationProperties.GetName(b) == "Project source");
            var checkout = screen.Editor.Path;
            source.SelectedIndex = 2;
            screen.Editor.Path = @"C:\work";
            screen.Editor.Title = "Northwind";
            screen.Editor.IdeaText = "Help store managers track orders in their own currency. " +
                "Start with a small web API and a cached exchange rate feed.";
            screen.Editor.Stack = ".NET 10, ASP.NET Core, SQLite, xUnit";
            Assert.True(screen.Editor.FromIdea);
            Assert.Equal(@"C:\work\Northwind", screen.Editor.Destination);
            var projectAccess = Assert.Single(pickers, c => System.Windows.Automation.AutomationProperties.GetName(c) ==
                "Maximum Codex access");
            Assert.Equal("Use task settings", Assert.IsType<Choice>(projectAccess.SelectedItem).Label);
            Render(window, "new-project");
            var setup = new SetupWindow(window, screen) { ShowActivated = false };
            setup.Show();
            setup.Db.SelectedIndex = 2;
            setup.Auth.SelectedIndex = 1;
            setup.Docker.IsChecked = true;
            setup.Client.IsChecked = true;
            CheckInputNames(setup);
            Render(setup, "setup");
            CheckWindowCaption(setup);
            setup.Goal.Text = "Build a customer lookup";
            setup.TemplateName.Text = "Example";
            Click(setup, "Save as…");
            Assert.Equal("Template saved.", setup.Notice.Text);
            setup.Personal.SelectedIndex = 0;
            Click(setup, "Use empty repository");
            Assert.Null(screen.Editor.Starter);
            source.SelectedIndex = 0;
            screen.Editor.Path = checkout;
            screen.Editor.Stack = "";
            CheckInputNames(window.TaskEditor);
            Render(window, "project");
            screen.Editor.UseWorktrees = false;
            Click(window, "Save");
            Assert.False(screen.Editing, screen.Editor.Error);
            var project = Assert.IsType<Project>(screen.Project);
            Assert.Equal("gpt-5.4", project.Model);
            Assert.Equal("medium", project.Effort);
            var projectTools = new ProjectTools(window, screen, new ExampleEnvironment())
            {
                Dialogs = prompts,
                WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
                ShowActivated = false
            };
            projectTools.Show();
            Pump(() => projectTools.Run.IsEnabled && projectTools.Findings.ItemsSource != null,
                () => projectTools.Status.Text);
            Render(projectTools, "tools");
            Assert.Equal(8, projectTools.Findings.Items.Count);
            Assert.False(projectTools.Create.IsEnabled);
            projectTools.Close();
            var previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try
            {
                CheckIdeas(window, screen, board);
                CheckHistory(window);
                if (Environment.GetEnvironmentVariable("SELKIE_HISTORY_FIXTURES") is { Length: > 0 } fixtures)
                    GitHistoryScale.Run(window, fixtures);
            }
            finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
            var harbor = new Project("Harbor API", new RepositoryPath(@"C:\work\Harbor"));
            board.Save(harbor);
            var active = new WorkItem(harbor.Id, "Verify webhook signatures");
            board.Save(active);
            board.Start(active.Id);
            screen.EditCommand.Execute(EditorMode.Settings);
            CompleteOnDispatcher(screen.SaveCommand.ExecuteAsync(null));

            WorkItem Add(string title, Priority priority = Priority.Normal)
            {
                var item = new WorkItem(project.Id, title).Edit(title, "", priority);
                board.Save(item);
                return item;
            }

            var done = Add("Fix invoice totals");
            board.Start(done.Id);
            Pump(() => board.Tasks(project.Id).Any(t => t.Stage == Stage.Review));
            board.Accept(done.Id);
            var review = Add("Document order filters");
            board.Start(review.Id);
            Pump(() => board.Tasks(project.Id).Any(t => t.Stage == Stage.Review));
            var failed = Add("Refresh carrier rates", Priority.High);
            board.Start(failed.Id);
            Pump(() => board.Tasks(project.Id).Any(t => t.Block == Block.Failure));
            Add("Paginate order history", Priority.High);
            Add("Test discount rules");
            Add("Update local fixtures", Priority.Low);
            Assert.True(window.TryShortcut(Key.N, ModifierKeys.Control | ModifierKeys.Alt, false));
            screen.Editor.Title = "Display the last update time";
            screen.Editor.Description = "Show when we fetched the rates and flag stale quotes.";
            window.UpdateLayout();
            var preview = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
                Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            window.TaskEditor.TaskTitle.RaiseEvent(preview);
            Assert.True(screen.Editing);
            Assert.True(window.TaskEditor.Advanced.IsVisible);
            Assert.False(window.TaskEditor.Options.IsVisible);
            Assert.False(screen.Editor.FullAccess);
            Render(window, "quick-task");
            window.TaskEditor.Advanced.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.True(window.TaskEditor.Options.IsVisible);
            Assert.Equal("Display the last update time", screen.Editor.Title);
            Assert.Contains("stale quotes", screen.Editor.Description);
            screen.Editor.Description = "";
            screen.Editor.Workflow = screen.Editor.Workflows[1];
            screen.Editor.Title = "Draft text";
            screen.Editor.FullAccess = true;
            screen.Editor.TemplateName = "Sample";
            screen.SaveTemplateCommand.Execute(null);
            screen.RefreshIfChanged();
            Pump(() => screen.Editor.DraftStatus == "Draft saved");
            var recovered = new WorkspaceLibrary(settings, new AttachmentStore(settings));
            Assert.Equal("Draft text", Assert.Single(recovered.Data.Drafts).Value.Title);
            CompleteOnDispatcher(screen.KeepDraftCommand.ExecuteAsync(null));
            screen.EditCommand.Execute(EditorMode.Quick);
            Assert.False(screen.Editor.QuickTask);
            Assert.Equal("Feature delivery", screen.Editor.Workflow.Plan?.Name);
            Assert.Equal("Draft text", screen.Editor.Title);
            Assert.False(screen.Editor.FullAccess);
            screen.Editor.Workflow = screen.Editor.Workflows[0];
            screen.Editor.Title = "Unrelated";
            screen.UseTemplateCommand.Execute("Sample");
            Assert.Equal("Feature delivery", screen.Editor.Workflow.Plan?.Name);
            Assert.Equal("Draft text", screen.Editor.Title);
            screen.Editor.Title = SampleWorkspace.Migration;
            screen.Editor.Description = "Speed up customer searches by email. The lookup scans the entire table " +
                "when a returning customer signs in.\n\n" +
                "Add an index on Customers.Email and compare the query plan before and after the migration. " +
                "Verify that duplicate addresses are rejected.";
            var logo = (BitmapSource)Descendants(window).OfType<Image>().Single().Source;
            var image = new PngBitmapEncoder();
            image.Frames.Add(BitmapFrame.Create(logo));
            using var png = new MemoryStream();
            image.Save(png);
            screen.PasteScreenshot(png.ToArray(), false);
            screen.Editor.Priority = Priority.Urgent;
            screen.Editor.Instructions = "Use the local test database only. Ask before applying the migration.\n\n" +
                "Run the customer lookup tests and include the query plan in the execution log.";
            Assert.Equal(KeyboardNavigationMode.Cycle, KeyboardNavigation.GetTabNavigation(window.TaskEditor));
            Assert.Equal("Task title", System.Windows.Automation.AutomationProperties.GetName(
                window.TaskEditor.TaskTitle));
            Render(window, "editor");
            var dependencies = Descendants(window).OfType<Expander>()
                .Single(e => Equals(e.Header, "Prerequisite tasks") && e.IsVisible);
            dependencies.IsExpanded = true;
            window.UpdateLayout();
            Assert.NotEmpty(screen.Editor.Candidates);
            Assert.Equal(screen.Editor.Candidates.Length, Descendants(dependencies).OfType<CheckBox>().Count());
            dependencies.IsExpanded = false;
            var thumbnail = Assert.Single(Descendants(window).OfType<AttachmentPreview>());
            Pump(() => thumbnail.Source != null, () => thumbnail.Status);
            Assert.True(thumbnail.Source!.IsFrozen);
            var original = Assert.Single(screen.Editor.Attachments);
            thumbnail.DataContext = new TaskAttachment(original.Path, new string('0', 64));
            Pump(() => thumbnail.Status == "File changed");
            thumbnail.DataContext = original;
            thumbnail.DataContext = new TaskAttachment(original.Path + ".missing.png", original.Digest);
            Pump(() => thumbnail.Status == "File missing");
            Assert.Null(thumbnail.Source);
            thumbnail.ClearValue(FrameworkElement.DataContextProperty);
            screen.RemoveFileCommand.Execute(Assert.Single(screen.Editor.Attachments));
            screen.Editor.Workflow = screen.Editor.Workflows[0];
            CheckWritingSpace(window);
            var access = Assert.Single(Descendants(window).OfType<CheckBox>(),
                b => b.IsVisible && Equals(b.Content, "Full access for this task"));
            Assert.False(access.IsChecked);
            access.IsChecked = true;
            Assert.True(screen.Editor.FullAccess);
            access.IsChecked = false;
            var title = screen.Editor.Title;
            var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
                0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent };
            window.TaskEditor.TaskTitle.RaiseEvent(escape);
            Assert.True(escape.Handled);
            Pump(() => !screen.Editing && screen.Available);
            screen.EditCommand.Execute(EditorMode.New);
            window.UpdateLayout();
            Assert.Equal(title, screen.Editor.Title);
            Click(window, "Create task");
            Pump(() => !screen.Editing);
            window.UpdateLayout();
            CheckPrompts(window, screen.Access!);
            var accessPrompts = new TestDialogs();
            window.Inspector.Dialogs = accessPrompts;
            Click(window, "Grant full access…");
            Assert.Contains("without approval", accessPrompts.LastPrompt);
            Assert.Equal("Grant full access", accessPrompts.LastAction);
            Assert.False(screen.Selected!.FullAccess);
            accessPrompts.Answer = MessageBoxResult.Yes;
            Click(window, "Grant full access…");
            Pump(() => screen.Selected!.FullAccess);
            var grantedId = screen.Selected.Id;
            Assert.Contains(screen.Dashboard.Grants, grant => grant.Item.Id == grantedId);
            Render(window, "access");
            screen.ShowOverviewCommand.Execute(null);
            Render(window, "access-overview");
            var grantedCard = Assert.Single(Descendants(window).OfType<Button>(), button =>
                button.IsVisible && button.DataContext is Selkie.Presentation.TaskAlert alert &&
                alert.Item.Id == grantedId);
            Assert.True(grantedCard.IsEnabled);
            Assert.NotNull(grantedCard.Command);
            grantedCard.Command.Execute(grantedCard.CommandParameter);
            window.UpdateLayout();
            Assert.Equal(grantedId, screen.Selected!.Id);
            Click(window, "Revoke full access…");
            Assert.Equal("Revoke full access", accessPrompts.LastAction);
            Pump(() => !screen.Selected!.FullAccess);
            screen.ToggleCommand.Execute(null);
            Pump(() => board.History(screen.Selected!.Id).Any(e => e.Source == "Output"));
            screen.RefreshIfChanged();
            Render(window, "board");
            Assert.True(screen.TaskWorking);
            Assert.False(window.Inspector.AccessAction.IsEnabled);
            sample.Request.SetResult();
            Pump(() => board.Tasks(project.Id).Any(t => t.Block == Block.Approval));
            screen.RefreshIfChanged();
            var outputPosition = screen.History.IndexOf("Passed 8 tests", StringComparison.Ordinal);
            var promptPosition = screen.History.IndexOf("Apply the index", StringComparison.Ordinal);
            Assert.True(outputPosition >= 0 && outputPosition < promptPosition);
            Render(window, "approval");
            Assert.False(screen.TaskWorking);
            Assert.False(screen.TaskQuiet);
            Assert.Contains("Waiting for approval", screen.Activity);
            screen.ShowOverviewCommand.Execute(null);
            var approval = Assert.Single(screen.Requests, r => r.Approval);
            Assert.Equal(2, screen.Dashboard.Projects.Length);
            Render(window, "overview");
            screen.OpenAlert(approval.Alert);
            window.UpdateLayout();
            screen.ToggleCommand.Execute(null);
            Click(window, "Approve once");
            Pump(() => board.Tasks(project.Id).Single(t => t.Id == screen.Selected!.Id).Stage == Stage.Review);
            screen.RefreshIfChanged();
            window.SearchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            var palette = window.Palette;
            Assert.True(palette.IsVisible);
            Assert.Contains(palette.Results.Items.OfType<PaletteEntry>(), row => row.Label == "New idea");
            palette.Query.Text = screen.Selected!.Title;
            Assert.Contains(palette.Results.Items.OfType<PaletteEntry>(), row => row.Label == screen.Selected.Title);
            palette.Query.Text = "Float selected task log";
            var floatLog = Assert.Single(palette.Results.Items.OfType<PaletteEntry>(),
                row => row.Label == "Float selected task log");
            floatLog.Invoke();
            floatLog.Invoke();
            var floating = Assert.Single(window.OwnedWindows.Cast<Window>(),
                view => view.Title.StartsWith("Selkie · selected"));
            Assert.True(Assert.IsType<TextBox>(floating.Content).IsReadOnly);
            floating.Close();
            palette.Query.Clear();
            Render(window, "search");
            Press(palette, Key.Down);
            Assert.Equal(1, palette.Results.SelectedIndex);
            Press(palette, Key.Up);
            Assert.Equal(0, palette.Results.SelectedIndex);
            Press(palette, Key.Escape);
            Assert.False(palette.IsVisible);
            Render(window, "review");
            CheckCompactBoard(window, screen);
            var workspace = new DeveloperWindow(window, screen)
            {
                ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Top = -30000, Left = -30000
            };
            workspace.Show();
            workspace.UpdateLayout();
            workspace.PathLabel.Text = @"C:\Code\Northwind";
            Assert.Single(workspace.Tabs.Items.Cast<TabItem>());
            Assert.Contains(Descendants(workspace).OfType<MarkdownText>(),
                m => m.SourceText.Contains(screen.Selected!.Description));
            Render(workspace, "workspace");
            workspace.Close();
            var inspector = window.Inspector;
            inspector.TaskMenu.OpenMenu();
            var actions = inspector.TaskMenu.ContextMenu!;
            Assert.True(actions.IsOpen);
            Assert.Same(screen, actions.DataContext);
            var duplicate = Assert.Single(actions.Items.OfType<MenuItem>(), m => Equals(m.Header, "Duplicate"));
            Assert.Same(screen.EditCommand, duplicate.Command);
            Assert.DoesNotContain(actions.Items.OfType<MenuItem>(), m => m.IsVisible && Equals(m.Header, "Move up"));
            actions.IsOpen = false;
            Assert.True(inspector.SummaryPanel.IsVisible);
            Assert.False(inspector.LogPanel.IsVisible);
            inspector.ConversationTab.IsChecked = true;
            window.UpdateLayout();
            Assert.False(inspector.SummaryPanel.IsVisible);
            inspector.LogTab.IsChecked = true;
            window.UpdateLayout();
            Assert.True(inspector.LogPanel.IsVisible);
            Assert.False(inspector.Details.IsVisible);
            var output = inspector.Output;
            Pump(() => output.ExtentHeight > output.ViewportHeight && LiveOutput.AtEnd(output));
            output.ScrollToHome();
            Pump(() => output.VerticalOffset == 0);
            Click(window, "Pin log");
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, () => { });
            Assert.Equal(0, output.VerticalOffset);
            Click(window, "Unpin log");
            inspector.LogTab.IsChecked = true;
            window.UpdateLayout();
            Pump(() => output.VerticalOffset > 0 && LiveOutput.AtEnd(output));
            Click(window, "Pin log");
            Render(window, "pinned-log");
            Assert.True(LiveOutput.AtEnd(output));
            CompleteOnDispatcher(screen.SaveLayoutAsync());
            Assert.True(new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.LogPinned);
            Assert.True(inspector.SummaryPanel.IsVisible);
            Assert.True(inspector.LogPanel.IsVisible);
            CheckReaders(window, screen);
            CheckScaledLayout(window);
            Click(window, "Unpin log");
            window.UpdateLayout();
            Assert.False(inspector.LogPanel.IsVisible);
            CompleteOnDispatcher(screen.SaveLayoutAsync());
            Assert.False(new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.LogPinned);
            Click(window, "Mark done");
            Assert.Equal(Stage.Done, screen.Selected!.Stage);
            Click(window, "Reopen");
            window.UpdateLayout();
            Assert.True(screen.CanContinue);
            Click(window, "Request changes");
            Assert.Equal(typeof(TaskReader), accessPrompts.LastView);
            window.Inspector.ExpandTask.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(typeof(TaskReader), accessPrompts.LastView);
            var chat = new TaskReader(window, false)
            {
                Dialogs = prompts,
                WindowState = WindowState.Normal, WindowStartupLocation = WindowStartupLocation.Manual,
                Top = window.Top, Left = window.Left, Width = window.Width, Height = window.Height,
                ShowActivated = false
            };
            chat.Show();
            chat.UpdateLayout();
            var chatTab = Descendants(chat).OfType<RadioButton>().Single(b => Equals(b.Content, "Conversation"));
            chatTab.IsChecked = true;
            chat.UpdateLayout();
            screen.Feedback = "Unsent feedback";
            chat.UpdateLayout();
            prompts.Answer = MessageBoxResult.No;
            Click(chat, "Discard draft");
            Assert.Equal("Unsent feedback", screen.Feedback);
            prompts.Answer = MessageBoxResult.Yes;
            Click(chat, "Discard draft");
            Assert.Empty(screen.Feedback);
            prompts.Answer = MessageBoxResult.No;
            screen.Feedback = "Add a regression test for duplicate addresses.";
            Click(chat, "Send changes");
            Pump(() => board.Tasks(project.Id).Single(t => t.Id == screen.Selected!.Id).Stage == Stage.Review);
            screen.RefreshIfChanged();
            Render(chat, "conversation");
            Assert.Equal(2, screen.Attempts.Attempts.Count);
            var latest = screen.Attempts.Attempts[0];
            Assert.StartsWith("630 tokens", latest.Usage);
            Assert.Contains("114 output", latest.Usage);
            Assert.Equal(latest, screen.Attempts.Selected);
            var timeline = Descendants(chat).OfType<RadioButton>().Single(b => Equals(b.Content, "History"));
            timeline.IsChecked = true;
            screen.Attempts.Selected = screen.Attempts.Attempts[1];
            Assert.StartsWith(1230.ToString("N0"), screen.Attempts.Selected.Usage);
            Assert.Contains(screen.Attempts.Selected.Timeline, row => row.Source == "Files");
            Assert.DoesNotContain(screen.Attempts.Selected.Messages, row => row.Source == "Follow-up");
            Render(chat, "history");
            CheckGitReview(chat, screen, settings);
            Assert.Contains(screen.Conversation, e => e.Source == "Follow-up");
            Assert.Contains(Descendants(chat).OfType<MarkdownText>(), b => b.SourceText.Contains("**regression"));
            chat.Close();
            Click(window, "Mark done");
            screen.EditCommand.Execute(EditorMode.Duplicate);
            Assert.False(screen.Editor.FullAccess);
            Assert.EndsWith("(copy)", screen.Editor.Title);
            window.UpdateLayout();
            var discard = Assert.IsType<TestDialogs>(window.Dialogs);
            discard.Answer = MessageBoxResult.No;
            Click(window, "Discard draft…");
            Assert.True(screen.Editing);
            Assert.Equal("Discard draft", discard.LastAction);
            discard.Answer = MessageBoxResult.Yes;
            Click(window, "Discard draft…");
            Pump(() => !screen.Editing);
            discard.Answer = MessageBoxResult.No;
            screen.EditCommand.Execute(EditorMode.Defaults);
            window.UpdateLayout();
            Click(window, "Data & diagnostics");
            Assert.Equal(typeof(DataWindow), Assert.IsType<TestDialogs>(window.Dialogs).LastView);
            screen.Editor.LargeText = true;
            CompleteOnDispatcher(screen.SaveCommand.ExecuteAsync(null));
            Assert.True(new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.LargeText);
            var savedContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var originalProject = screen.Project!;
            screen.Project = originalProject with { Path = new RepositoryPath(directory.FullName) };
            File.WriteAllText(Path.Combine(directory.FullName, "Program.cs"), "Console.WriteLine(\"Northwind\");");
            var serviceRuns = new RunSession(new LocalRunFactory(new WindowsCredentials()));
            var studio = new StudioWindow(window, screen, serviceRuns) { ShowActivated = false, Dialogs = prompts };
            studio.Show();
            Preview(studio, Key.Space);
            Assert.True(studio.HandleStudioKey(Key.J, ModifierKeys.Control));
            Assert.True(studio.HandleStudioKey(Key.Escape, ModifierKeys.None));
            var initialWidth = studio.Width;
            studio.Width = 960;
            studio.UpdateLayout();
            Click(studio, "Coding chat");
            studio.UpdateLayout();
            Assert.False(studio.Pages.IsVisible);
            Click(studio, "Coding chat");
            studio.Width = initialWidth;
            studio.UpdateLayout();
            Assert.True(studio.Pages.IsVisible);
            Assert.True(studio.HandleStudioKey(Key.F, ModifierKeys.Control | ModifierKeys.Shift));
            Assert.True(studio.HandleStudioKey(Key.D4, ModifierKeys.Control));
            Assert.True(studio.ExplorerTab.IsSelected);
            Assert.True(studio.HandleStudioKey(Key.D1, ModifierKeys.Control));
            Assert.True(studio.LaunchTab.IsSelected);
            Assert.False(studio.HandleStudioKey(Key.D9, ModifierKeys.Control));
            Assert.Equal(Visibility.Collapsed, studio.DeliveryTab.Visibility);
            Assert.True(screen.Workspace.FocusStudio);
            studio.FocusMode.IsChecked = false;
            studio.FocusMode.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(Visibility.Visible, studio.DeliveryTab.Visibility);
            studio.Label.Text = "Northwind API";
            studio.Command.Text = "dotnet run --project src/Northwind.Api";
            studio.Endpoint.Text = "http://localhost:5060/";
            studio.UpdateLayout();
            Assert.True(studio.StartButton.IsVisible);
            Assert.False(studio.StopButton.IsVisible);
            Assert.False(studio.RestartButton.IsVisible);
            Assert.False(studio.Diagnostics.IsVisible);
            CheckInputNames(studio.Pages);
            CheckPickerEscape(studio, studio.Profiles);
            Render(studio, "run");
            studio.InspectorTab.IsSelected = true;
            studio.RequestMethod.SelectedValue = "MCP call";
            studio.RequestUrl.Text = "http://localhost:5077/mcp";
            studio.RequestName.Text = "Currency · USD to GBP";
            studio.ToolName.Text = "get_rate";
            studio.RequestBody.Text = "{\n  \"from\": \"USD\",\n  \"to\": \"GBP\"\n}";
            studio.RequestResult.Text = "Example response\n\n{\n  \"rate\": 0.781465,\n  \"source\": \"ECB\",\n" +
                "  \"publicationDate\": \"2026-12-18\"\n}";
            studio.Expected.Text = "publicationDate";
            CheckInputNames(studio.Pages);
            Render(studio, "inspector");
            Assert.Contains(Descendants(studio.RequestMethod).OfType<TextBlock>(), b => b.Text == "MCP call");
            Assert.True(studio.SendButton.IsVisible);
            studio.StoreRequest.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Single(screen.Workspace.Requests[originalProject.Id]);
            CheckInspector(studio, prompts);
            studio.Pages.SelectedIndex = 0;
            Assert.True(studio.StartButton.IsEnabled);
            studio.FeedbackTab.IsSelected = true;
            studio.UpdateLayout();
            Assert.True(studio.Message.IsVisible);
            studio.ExplorerTab.IsSelected = true;
            studio.FilterPath.Text = "Program.cs";
            Pump(() => studio.Files.Items.Count == 1);
            ((TreeViewItem)studio.Files.Items[0]).IsSelected = true;
            Pump(() => studio.SourceCode.Text.Contains("Northwind"));
            studio.SourceCode.SelectAll();
            studio.SourceCode.Focus();
            Render(studio, "explorer");

            Click(studio, "Coding chat");
            studio.Prompt.Text = "Add a health endpoint and a test for the currency feed.";
            Render(studio, "coding");
            Click(studio, "Coding chat");
            CheckStudioActions(studio, serviceRuns, prompts, directory.FullName);
            var experiments = new ExperimentWindow(studio, screen) { ShowActivated = false };
            experiments.Show();
            experiments.Goal.Text = "Help store managers compare daily sales in their own currency.";
            Render(experiments, "experiments");
            experiments.Close();

            var sampleFile = Path.Combine(directory.FullName, "orders.db");
            File.Open(sampleFile, FileMode.CreateNew).Dispose();
            using (var demo = new DevelopmentDatabase("SQLite", sampleFile))
            {
                demo.Query("CREATE TABLE orders(order_id INTEGER PRIMARY KEY, store TEXT, currency TEXT, total REAL)");
                demo.Query("INSERT INTO orders VALUES (101,'London','GBP',127.95),(102,'Paris','EUR',135.40)," +
                    "(103,'Seattle','USD',318.50),(104,'Sydney','AUD',94.25)");
            }
            var database = new DatabaseWindow(studio) { ShowActivated = false, Dialogs = prompts };
            database.Show();
            prompts.Path = sampleFile;
            Click(database, "SQLite file…");
            Assert.Equal(sampleFile, database.Connection.Password);
            Click(database, "Connect");
            Pump(() => database.Body.IsEnabled);
            Assert.Single(database.Tables.Items.Cast<object>());
            database.Sql.Text = "SELECT * FROM orders";
            Click(database, "Browse rows");
            Pump(() => database.Body.IsEnabled);
            Assert.Equal(4, database.Result.Items.Count);
            Render(database, "database");
            CheckSql(database, prompts, directory.FullName);
            database.Close();
            Assert.True(studio.SourceCode.IsVisible);
            var editorWindow = new SourceWindow(studio, directory.FullName, new SourceDocument(directory.FullName, "Program.cs"))
                { ShowActivated = false, Dialogs = prompts };
            editorWindow.Show();
            Assert.NotNull(editorWindow.Editor.SyntaxHighlighting);
            editorWindow.Editor.Text = "var builder = WebApplication.CreateBuilder(args);\n" +
                "var app = builder.Build();\n\napp.MapGet(\"/health\", () => new { status = \"ready\" });\n\napp.Run();\n";
            editorWindow.Line.Text = "4";
            Click(editorWindow, "Go");
            Assert.Equal(4, editorWindow.Editor.TextArea.Caret.Line);
            Click(editorWindow, "Save");
            Pump(() => editorWindow.IsEnabled);
            Assert.False(editorWindow.SaveButton.IsEnabled, editorWindow.Status.Text);
            Render(editorWindow, "source-editor");
            CheckSource(editorWindow, prompts);
            editorWindow.Close();
            studio.TemplatesTab.IsSelected = true;
            Render(studio, "templates");
            Assert.Contains("WebApplication", studio.KitSource.Text);
            CheckKits(studio, directory.FullName);
            studio.DeliveryTab.IsSelected = true;
            var dist = directory.CreateSubdirectory("dist");
            File.WriteAllText(Path.Combine(dist.FullName, "index.html"), "<main>Northwind</main>");
            studio.UpdateLayout();
            Descendants(studio).OfType<Button>().Single(b => Equals(b.Content, "Scan files"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(() => studio.Manifest.Text.Contains("index.html"));
            studio.Notes.Text = "Northwind status page\n\n## Run\n\nExtract the ZIP and open index.html in your browser.";
            CheckDelivery(studio, prompts, directory.FullName);
            Render(studio, "delivery");
            if (Environment.GetEnvironmentVariable("SELKIE_BROWSER_TEST") == "1")
                ExerciseBrowser(studio, serviceRuns, directory.FullName);
            studio.Close();
            CheckStudioFailures(window, screen, settings.Value.FilePath);
            screen.Project = originalProject;
            screen.Workspace.LaunchHistory.Add(new Selkie.Presentation.LaunchEntry
            {
                Root = originalProject.Path.Value, Name = "Northwind API", Started = DateTime.UtcNow
            });
            var activityView = new ActivityWindow(window, screen, null) { ShowActivated = false };
            activityView.Show();
            Pump(() => activityView.Reload.IsEnabled && activityView.Entries.Items.Count > 0);
            Render(activityView, "activity");
            activityView.Kind.SelectedIndex = 3;
            Assert.Single(activityView.Entries.Items.Cast<object>());
            activityView.Query.Text = "unmatched-activity";
            Assert.Empty(activityView.Entries.Items.Cast<object>());
            activityView.Query.Clear();
            activityView.Kind.SelectedIndex = 0;
            foreach (var row in activityView.Entries.Items.Cast<ActivityEntry>())
            {
                activityView.Entries.SelectedItem = row;
                Assert.Equal(row.Title, activityView.NameLabel.Text);
                Assert.True(activityView.Open.IsEnabled);
                Assert.NotNull(activityView.Details.Text);
            }
            activityView.Open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.NotNull(activityView.OpenSelected);
            var ids = screen.Roadmap.Take(7).Select(t => t.Id).ToArray();
            var monitor = new PlanMonitor(window, screen, ids) { ShowActivated = false };
            monitor.Show();
            CheckInputNames(monitor);
            Render(monitor, "run-plan");
            Assert.Contains(Descendants(monitor.Mode).OfType<TextBlock>(), b => b.Text == "Supervised");
            Assert.Equal(ids.Length, monitor.Cards.SelectedItems.Count);
            Assert.Contains($"{ids.Length} selected", monitor.SelectionStatus.Text);
            var grants = screen.Roadmap.Take(ids.Length).Count(item => item.FullAccess);
            Assert.Contains($"{grants} full access", monitor.SelectionStatus.Text);
            Assert.False(monitor.StartRun.IsEnabled);
            Assert.Contains("all projects", monitor.SelectionStatus.Text);
            Assert.False(monitor.PauseRun.IsEnabled);
            Assert.False(monitor.StopRun.IsEnabled);
            monitor.Cards.UnselectAll();
            Assert.False(monitor.StartRun.IsEnabled);
            Assert.False(monitor.CopyReport.IsEnabled);
            monitor.Cards.SelectedIndex = 0;
            monitor.Limit.Text = "-1";
            Assert.False(monitor.StartRun.IsEnabled);
            Assert.True(monitor.CopyReport.IsEnabled);
            monitor.Close();
            try { CheckMemory(window, screen); }
            finally { SynchronizationContext.SetSynchronizationContext(savedContext); }
            var accepted = screen.Selected!;
            screen.ArchiveCommand.Execute(null);
            Assert.False(screen.HasTask);
            window.SearchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            palette.Query.Text = "regression test";
            palette.FindAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(() => !screen.Search.FindCommand.IsRunning && palette.Status.Text != "Searching…");
            Assert.Single(screen.Search.Matches);
            Press(palette, Key.Enter);
            Assert.False(palette.IsVisible);
            Assert.True(screen.ShowArchived);
            Assert.Equal(accepted.Id, screen.Selected!.Id);
            screen.ArchiveCommand.Execute(null);
            screen.Search.Query = "";
            screen.SelectCommand.Execute(accepted);
            CheckPlanning(window, screen, board, project, directory.FullName);
            screen.SelectCommand.Execute(accepted);
            CheckBoardEdges(window, screen);
            var graphTask = new WorkItem(project.Id, "Review order validation")
                .WithWorkflow(library.Data.VisualWorkflows.First());
            board.Save(graphTask);
            board.Start(graphTask.Id);
            Pump(() => board.Tasks(project.Id).Single(t => t.Id == graphTask.Id).AwaitingInput);
            screen.ChooseCommand.Execute(project);
            screen.SelectCommand.Execute(graphTask);
            screen.RefreshIfChanged();
            window.Inspector.TaskMenu.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => Equals(item.Header, "View flow")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(typeof(DesignerWindow), accessPrompts.LastView);
            var progress = new DesignerWindow(window, screen, true)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
                Width = 1040, Height = 800, ShowActivated = false
            };
            progress.Show();
            Render(progress, "progress");
            Assert.Contains(Descendants(progress).OfType<GraphTile>(), tile => tile.Detail.Text == "Running");
            progress.Close();
            board.Stop(graphTask.Id);
            CheckRepositoryDialogs(window, screen, board, prompts, directory.FullName);
            CheckSidebarNavigation(window);
            CheckShortcuts(window, screen);
            var detached = new Selkie.Presentation.LaunchProfile
            {
                Name = "Detached", Command = "'done'", StopCommand = "Add-Content stopped.txt yes"
            };
            CompleteOnDispatcher(launches.Change(directory.FullName, detached, true));
            var launcher = launches.Find(directory.FullName, detached.Name)!;
            CompleteOnDispatcher(launcher.Completion);
            Assert.Equal("Exit 0", launcher.Status);
            Assert.True(launches.NeedsStop);
            window.Close();
            Pump(() => !window.IsVisible);
            Assert.Single(File.ReadAllLines(Path.Combine(directory.FullName, "stopped.txt")));
        }
        finally
        {
            if (window.IsVisible) window.Close();
            Pump(() => !window.IsVisible);
            CompleteOnDispatcher(library.DisposeAsync().AsTask());
            CompleteOnDispatcher(board.DisposeAsync().AsTask());
            foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            directory.Delete(true);
            app.Shutdown();
        }
    }

    private static void CheckPlanControls(Window window, string folder)
    {
        using var logs = new LoggerFactory();
        var sample = new SampleWorkspace();
        var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder, "plan.db") });
        var store = new SqliteStore(options);
        var project = new Project("Harbor API", new RepositoryPath(folder));
        store.Save(project);
        var board = TestBoard.Create(store, sample, logs.CreateLogger<Board>(), sample,
            new GitWorkspace(), new StackVerifier());
        var library = new WorkspaceLibrary(options, new AttachmentStore(options));
        try
        {
            var first = new WorkItem(project.Id, "Read daily exchange rates in Rates.cs");
            var second = new WorkItem(project.Id, "Refresh the cache in Rates.cs")
                .WithFullAccess(true).WithDependencies([first.Id]);
            board.Save(first);
            board.Save(second);
            library.Data.LastProject = project.Id;
            var screen = new BoardViewModel(board, sample, sample, library, sample);
            var prompts = new TestDialogs();
            var monitor = new PlanMonitor(window, screen, [first.Id, second.Id])
                { ShowActivated = false, Dialogs = prompts };
            monitor.Show();
            try
            {
                monitor.UpdateLayout();
                Assert.True(monitor.StartRun.IsEnabled, monitor.SelectionStatus.Text);
                Assert.Contains("1 full access", monitor.SelectionStatus.Text);
                Assert.Single(Descendants(monitor.Cards).OfType<TextBlock>(), b => b.Text == "Full access granted");
                monitor.Mode.SelectedValue = PlanMode.Assisted;
                Assert.Contains("acceptance", monitor.Hint.Text);
                monitor.Mode.SelectedValue = PlanMode.Autonomous;
                Assert.Contains("parallel", monitor.Hint.Text);
                monitor.Mode.SelectedValue = PlanMode.Supervised;
                Descendants(monitor).OfType<Expander>().Single(e =>
                    Equals(e.Header, "Dependencies and shared files")).IsExpanded = true;
                Assert.Contains("Same file", monitor.Edges.Text);
                Assert.Contains(first.Title, monitor.Edges.Text);
                monitor.Cards.UnselectAll();
                Assert.False(monitor.StartRun.IsEnabled);
                monitor.Cards.SelectedItems.Add(screen.Roadmap.Single(t => t.Id == second.Id));
                Assert.Contains("prerequisites", monitor.SelectionStatus.Text);
                monitor.Cards.SelectAll();
                monitor.Limit.Text = "-1";
                Assert.False(monitor.StartRun.IsEnabled);
                monitor.Limit.Text = "0";
                Assert.True(monitor.StartRun.IsEnabled);
                monitor.StartRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(() => monitor.PauseRun.IsEnabled);
                Assert.False(monitor.StartRun.IsEnabled);
                Assert.False(monitor.Cards.IsEnabled);
                Assert.True(monitor.StopRun.IsEnabled);
                monitor.PauseRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(() => !screen.Running && monitor.Cards.IsEnabled);
                Assert.False(monitor.PauseRun.IsEnabled);
                Assert.True(monitor.StopRun.IsEnabled);
                Assert.False(monitor.ContinueRun.IsEnabled);
                monitor.StopRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(() =>
                {
                    screen.RefreshIfChanged();
                    return !monitor.StopRun.IsEnabled && monitor.ContinueRun.IsEnabled;
                });
                monitor.ContinueRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Contains("Resume pending", prompts.LastPrompt);
                Assert.False(screen.Running);
                prompts.Answer = MessageBoxResult.Yes;
                monitor.ContinueRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(() => monitor.PauseRun.IsEnabled, () => monitor.Notice.Text);
                Assert.Contains("Resumed", monitor.History.Text);
                monitor.StopRun.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(() =>
                {
                    screen.RefreshIfChanged();
                    return !monitor.StopRun.IsEnabled;
                });
            }
            finally { monitor.Close(); }
        }
        finally
        {
            CompleteOnDispatcher(library.DisposeAsync().AsTask());
            CompleteOnDispatcher(board.DisposeAsync().AsTask());
        }
    }

    private static void CheckGitReview(TaskReader reader, BoardViewModel screen, IOptions<StorageOptions> settings)
    {
        var original = screen.Selected!;
        screen.Selected = new WorkItem(original.ProjectId, original.Title).Start(isolated: true)
            .RecordBase("abc").Attach("sample").Complete("Ready");
        reader.ChangesTab.IsChecked = true;
        const string patch = """
            diff --git a/Data/CustomerStore.cs b/Data/CustomerStore.cs
            --- a/Data/CustomerStore.cs
            +++ b/Data/CustomerStore.cs
            @@ -15,10 +15,12 @@
             public class CustomerStore
             {
                 public async Task<Customer?> Find(string email)
                 {
            -        var all = await db.Customers.ToListAsync();
            -        return all.FirstOrDefault(c => c.Email == email);
            +        // Use the unique email index.
            +        return await db.Customers
            +            .AsNoTracking()
            +            .SingleOrDefaultAsync(c => c.Email == email);
                 }
             }
            """;
        screen.Changes = new GitReview(@"C:\work\Northwind", "feature/customer-email", "main", "def", "abc", patch)
        {
            Repository = "sample/Northwind",
            PullStatus = "#42   ·   Draft   ·   MERGEABLE",
            PullUrl = "https://github.com/sample/Northwind/pull/42",
            Files = [new GitFile("Data/CustomerStore.cs", "M", patch, true),
                new GitFile("Tests/CustomerLookup.cs", "A", "@@ -0,0 +1 @@\n+// Test duplicate addresses", true)]
        };
        screen.GitStatus = "feature/customer-email   →   main   ·   deff3210";
        screen.Files[0].Included = true;
        Assert.Equal(["Data/CustomerStore.cs"], screen.SelectedPaths());
        screen.SelectedLine = screen.Lines.First(row => row.Right == 22);
        screen.NoteText = "Check that duplicate addresses are rejected.";
        screen.AddNoteCommand.Execute(null);
        CompleteOnDispatcher(screen.SaveLayoutAsync());
        Assert.Equal(22, Assert.Single(new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.ReviewNotes).Line);
        CheckReviewConfirmations(reader, screen);
        Render(reader, "diff");
        var sides = Descendants(reader).OfType<ComboBox>().Single(c => c.IsVisible);
        Assert.Contains(Descendants(sides).OfType<TextBlock>(), t => t.Text == "After");
        sides.SelectedIndex = 1;
        Assert.Equal("Before", screen.NoteSide);
        Assert.Contains(Descendants(reader).OfType<DiffCode>(), c => c.Code.Contains("AsNoTracking"));
        reader.UnifiedMode.IsChecked = true;
        reader.UpdateLayout();
        Assert.Contains(Descendants(reader).OfType<TextBox>(), box => box.IsVisible && box.Text.Contains("AsNoTracking"));
        reader.UnifiedMode.IsChecked = false;
        reader.UpdateLayout();
        var draft = Descendants(reader).OfType<Button>().Single(b => Equals(b.Content, "Draft feedback"));
        draft.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("CustomerStore.cs:22", screen.Feedback);
        screen.RemoveNoteCommand.Execute(Assert.Single(screen.Notes));
        CheckReaderActions(reader, screen, Path.GetDirectoryName(settings.Value.FilePath)!);
        CompleteOnDispatcher(screen.SaveLayoutAsync());
        Assert.Empty(new WorkspaceLibrary(settings, new AttachmentStore(settings)).Data.ReviewNotes);
        screen.Selected = original;
        screen.Changes = null;
    }

    private static void CheckReaderActions(TaskReader reader, BoardViewModel screen, string root)
    {
        var dialogs = Assert.IsType<TestDialogs>(reader.Dialogs);
        root = Directory.CreateDirectory(Path.Combine(root, "review-fixture")).FullName;
        var original = screen.Changes!;
        var editor = screen.Workspace.EditorPath;
        reader.ChangesTab.IsChecked = true;
        reader.UpdateLayout();
        void Press(string label) => Descendants(reader).OfType<Button>().Single(b => Equals(b.Content, label))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            Press("Draft feedback");
            Assert.Contains("add a comment", screen.GitStatus);
            Press("sample/Northwind");
            Assert.Equal(original.PullUrl, dialogs.ExternalTarget);
            dialogs.FailOpen = true;
            Press("sample/Northwind");
            Assert.Contains("Unable to open", screen.GitStatus);
            screen.Changes = original with { Directory = root, PullUrl = null, Conflicts = "Both changed Store.cs" };
            reader.UpdateLayout();
            Press("Open folder");
            Assert.Contains("Unable to open", dialogs.LastPrompt);
            dialogs.FailOpen = false;
            Press("Open folder");
            Assert.Equal(root, dialogs.ExternalTarget);
            Press("sample/Northwind");
            Assert.Contains("Check PR status", screen.GitStatus);
            screen.Workspace.EditorPath = "";
            dialogs.Path = null;
            Press("Open in editor");
            Assert.Empty(screen.Workspace.EditorPath);
            dialogs.Path = Path.Combine(root, "unknown.exe");
            Press("Choose editor…");
            Assert.Contains("Choose Zed", screen.GitStatus);
            dialogs.Path = Path.Combine(root, "Code.exe");
            File.WriteAllText(dialogs.Path, "");
            Press("Choose editor…");
            Assert.Equal(dialogs.Path, screen.Workspace.EditorPath);
            Press("Open in editor");
            Assert.DoesNotContain("Editor selected", screen.GitStatus);
            Press("Draft resolution request");
            Assert.Contains("Both changed Store.cs", screen.Feedback);
            Assert.True(reader.ChatTab.IsChecked);
        }
        finally
        {
            screen.Workspace.EditorPath = editor;
            dialogs.Path = null;
            dialogs.ExternalTarget = null;
            dialogs.FailOpen = false;
            screen.Changes = original;
        }
    }

    private static void CheckPlanning(Window window, BoardViewModel screen, Board board, Project project,
        string root)
    {
        var before = board.Tasks(project.Id).Count;
        screen.OpenPlanCommand.Execute(null);
        window.UpdateLayout();
        var overlay = Descendants(window).OfType<PlanOverlay>().Single();
        var dialogs = new TestDialogs();
        overlay.Dialogs = dialogs;
        Click(window, "Import Markdown");
        var file = Path.Combine(root, "goal.md");
        dialogs.Path = file;
        File.WriteAllText(file, new string('x', 128 * 1024 + 1));
        Click(window, "Import Markdown");
        Assert.Contains("128 KiB", screen.PlanStatus);
        const string goal = "Support filtering orders by date range and document the new query.";
        File.WriteAllText(file, goal);
        Click(window, "Import Markdown");
        Pump(() => screen.Goal == goal);
        File.Delete(file);
        screen.GenerateCommand.Execute(null);
        Render(window, "planner");
        Assert.Equal(2, screen.Proposal.Length);
        Assert.Equal(before, board.Tasks(project.Id).Count);
        Click(window, "Refine proposal");
        Assert.Contains(screen.Proposal[0].Title, screen.Goal);
        screen.Proposal[1].Prerequisites = "9";
        Click(window, "Stage and run plan…");
        Assert.Null(dialogs.LastView);
        Assert.True(screen.Planning);
        screen.AddPlanCommand.Execute(null);
        Assert.True(screen.Planning);
        Assert.Equal(before, board.Tasks(project.Id).Count);
        screen.Proposal[1].Prerequisites = "1";
        Click(window, "Stage and run plan…");
        Pump(() => dialogs.LastView == typeof(PlanMonitor));
        Assert.False(board.Running);
        Assert.False(screen.Planning);
        Assert.Equal(before + 2, board.Tasks(project.Id).Count);
    }

    private static void CheckScaledLayout(Window window)
    {
        var root = (FrameworkElement)window.Content;
        foreach (var scale in new[] { 1.25, 1.5 })
        {
            var width = (int)Math.Ceiling(root.ActualWidth * scale);
            var height = (int)Math.Ceiling(root.ActualHeight * scale);
            var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var inspector = Descendants(root).OfType<TaskInspector>().Single();
            var log = Descendants(inspector).OfType<TextBox>().Single(b => b.IsReadOnly && b.IsVisible);
            var edge = log.TranslatePoint(new Point(0, log.ActualHeight), root).Y;
            Assert.InRange(height - edge * scale, 19 * scale, 21 * scale);
        }
    }

    private static void CheckBoardEdges(Window window, BoardViewModel screen)
    {
        var task = screen.Selected;
        CheckSpacing();
        screen.SelectCommand.Execute(null);
        Render(window, "lanes");
        CheckSpacing();

        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        CheckSpacing();
        screen.SelectCommand.Execute(task);
        CheckSpacing();

        window.Opacity = 0;
        window.WindowState = WindowState.Maximized;
        CheckSpacing();
        screen.SelectCommand.Execute(null);
        CheckSpacing();

        void CheckSpacing()
        {
            window.UpdateLayout();
            var header = ((MainWindow)window).TitleBar;
            var buttons = Descendants(header).OfType<Button>().Where(b => b.IsVisible).ToArray();
            var main = (MainWindow)window;
            var create = Assert.Single(Descendants(main.ProjectBar).OfType<Button>(),
                b => Equals(b.CommandParameter, EditorMode.New));
            var run = main.StudioButton;
            Assert.DoesNotContain(create, buttons);
            Assert.DoesNotContain(run, buttons);
            Assert.False(main.StopAll.IsVisible);
            var top = main.Scheduler.TranslatePoint(new Point(), header).Y;
            Assert.True(top >= (window.WindowState == WindowState.Maximized ? 20 : 10));
            Assert.True(create.TranslatePoint(new Point(), run).X - run.ActualWidth >= 10);
            Assert.True(run.TranslatePoint(new Point(), header).Y >= header.ActualHeight + 16);
            Assert.True(main.SearchButton.TranslatePoint(new Point(), main.Scheduler).X +
                main.SearchButton.ActualWidth <= -10);
            Assert.All(buttons, b => Assert.InRange(b.TranslatePoint(new Point(), header).X,
                0, header.ActualWidth - b.ActualWidth));
            var board = main.BoardLanes;
            Assert.Same(screen.Lanes, board.ItemsSource);
            var inspector = Assert.Single(Descendants(window).OfType<TaskInspector>());
            FrameworkElement bottom = screen.HasTask ? inspector.SummaryPanel : board;
            Assert.True(bottom.IsVisible);
            var edge = bottom.TranslatePoint(new Point(0, bottom.ActualHeight), window).Y;
            var space = window.ActualHeight - edge;
            Assert.InRange(space, 19, 21);
        }
    }

    private static void CheckReaders(Window window, BoardViewModel screen)
    {
        var selected = screen.Selected;
        foreach (var showLog in new[] { false, true })
        {
            var tooltip = showLog ? "Open execution log fullscreen" : "Open task details fullscreen";
            Assert.Single(Descendants(window).OfType<Button>(), b => b.IsVisible && Equals(b.ToolTip, tooltip));
            var reader = new TaskReader(window, showLog);
            Assert.Equal(WindowState.Maximized, reader.WindowState);
            Assert.Equal(WindowStyle.None, reader.WindowStyle);
            reader.WindowState = WindowState.Normal;
            reader.WindowStartupLocation = WindowStartupLocation.Manual;
            reader.Left = window.Left;
            reader.Top = window.Top;
            reader.Width = window.Width;
            reader.Height = window.Height;
            reader.ShowActivated = false;
            reader.Show();
            Render(reader, showLog ? "log" : "details");
            var boxes = Descendants(reader).OfType<TextBox>().Where(b => b.IsVisible).ToArray();
            Assert.All(boxes, b => Assert.True(b.IsReadOnly));
            if (showLog)
            {
                var log = Assert.Single(boxes);
                Assert.Equal(screen.History, log.Text);
                var history = screen.History;
                screen.History = string.Join(Environment.NewLine, Enumerable.Range(1, 200));
                reader.UpdateLayout();
                log.ScrollToLine(50);
                reader.UpdateLayout();
                var position = log.VerticalOffset;
                Assert.True(position > 0);
                log.Select(log.Text.IndexOf("60", StringComparison.Ordinal), 2);
                screen.History += Environment.NewLine + "New output";
                reader.UpdateLayout();
                Assert.EndsWith("New output", log.Text);
                Assert.Equal(position, log.VerticalOffset);
                Assert.Equal("60", log.SelectedText);
                CheckWheelUp(log);
                screen.History = history;
                var tab = Descendants(reader).OfType<RadioButton>().Single(b => Equals(b.Content, "Task details"));
                tab.IsChecked = true;
                reader.UpdateLayout();
                Assert.False(log.IsVisible);
                reader.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(reader),
                    0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            }
            else
            {
                Assert.Contains(Descendants(reader).OfType<MarkdownText>(),
                    b => b.IsVisible && b.SourceText == selected!.Result);
                Assert.Contains(boxes, b => b.Text == selected!.Instructions);
                Assert.Contains(boxes, b => b.Text == selected!.Description);
                var exit = Descendants(reader).OfType<Button>().Single(b => Equals(b.Content, "Exit fullscreen   Esc"));
                exit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Assert.False(reader.IsVisible);
            Assert.Same(selected, screen.Selected);
        }
    }

    private static void CheckMemory(Window owner, BoardViewModel board)
    {
        Assert.Contains(Descendants(owner).OfType<Button>(), b => b.IsVisible && Equals(b.Content, "Memory"));
        var editor = board.EditMemory();
        var memory = new MemoryWindow(owner, editor)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
            ShowActivated = false, ShowInTaskbar = false
        };
        memory.Show();
        var architecture = Descendants(memory).OfType<TextBox>().Single(t =>
            System.Windows.Automation.AutomationProperties.GetName(t) == "Architecture");
        architecture.Text = "Northwind is an ASP.NET Core ordering service.\n\n" +
            "The API maps HTTP requests to application handlers. Domain objects enforce pricing and order rules. " +
            "Persistence uses EF Core and SQLite.\n\n" +
            "The rates worker publishes an immutable snapshot. The order service reads it without calling the feed.";
        editor.Stack = ".NET 10  ·  ASP.NET Core  ·  EF Core  ·  SQLite  ·  xUnit";
        editor.Guidelines = "Keep domain rules independent of EF Core.\n\n" +
            "Pass cancellation tokens through asynchronous calls. Use TimeProvider for time-sensitive tests.\n\n" +
            "Cover each change with a regression test.";
        editor.Notes = "Work in the local test database. Run the customer lookup tests before changing an index.";
        editor.ShareSummaries = true;
        Render(memory, "memory");
        editor.Tab = 1;
        memory.UpdateLayout();
        var add = Descendants(memory).OfType<Button>().Single(b => Equals(b.Content, "＋  Add decision"));
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var old = editor.Decisions.Single();
        old.Title = "Refresh exchange rates on every request";
        old.Reason = "The original prototype favored simplicity. A feed outage could block order entry.";
        old.ToggleCommand.Execute(null);
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var decision = editor.Decisions.First();
        decision.Title = "Keep the last successful rate snapshot";
        decision.Reason = "A background worker refreshes rates hourly. During an outage, orders can use the last " +
            "known quote and display its timestamp.";
        Render(memory, "memory-decisions");
        editor.Tab = 2;
        memory.UpdateLayout();
        editor.Selected = editor.Outcomes.Single(o => o.Task.Title == SampleWorkspace.Migration);
        editor.Selected.Text = "Customer email lookup uses a unique index. " +
            "Check the query plan and duplicate email regression test after schema changes.";
        Render(memory, "memory-outcomes");
        editor.Goal = "Add international order totals";
        editor.Tab = 3;
        Pump(() => !editor.Busy);
        Assert.Contains("Northwind is an ASP.NET Core", editor.Context);
        Assert.Contains(decision.Title, editor.Context);
        Assert.DoesNotContain(old.Title, editor.Context);
        Assert.Contains(editor.Selected.Text, editor.Context);
        Render(memory, "memory-preview");
        var save = Descendants(memory).OfType<Button>().Single(b => Equals(b.Content, "Save memory"));
        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(() => !memory.IsVisible);
        board.RefreshIfChanged();
        Assert.Equal(editor.Architecture, board.EditMemory().Architecture);
    }

    private static void Preview(Window target, Key key) =>
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target),
            Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static void CheckPromptShortcuts(Window owner)
    {
        foreach (var key in new[] { Key.N, Key.Y, Key.Escape })
        {
            var prompt = new PromptWindow(owner, "Review changes", "", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No, null) { ShowActivated = false };
            prompt.Loaded += (_, _) =>
            {
                Preview(prompt, Key.PageDown);
                Preview(prompt, Key.PageUp);
                Preview(prompt, Key.A);
                Preview(prompt, key);
                if (prompt.IsVisible) prompt.Close();
            };
            Assert.Equal(key == Key.Y, prompt.ShowDialog() == true);
        }
        var warning = new PromptWindow(owner, "Remove this item?", "Remove", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No, "Remove") { ShowActivated = false };
        warning.Show();
        Preview(warning, Key.Y);
        Preview(warning, Key.N);
        Assert.True(warning.IsVisible);
        warning.Decline.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(warning.IsVisible);
    }

    private static void CheckHistory(Window owner)
    {
        var folder = Directory.CreateTempSubdirectory("selkie-timeline-");
        try
        {
            HistoryFixture.Initialize(folder.FullName);
            var project = new Project("Northwind", new RepositoryPath(folder.FullName));
            var history = new ProjectHistory(new GitWorkspace(), project);
            var window = new GitHistoryWindow(owner, history)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
                ShowActivated = false, ShowInTaskbar = false
            };
            window.Show();
            Pump(() => history.Patch.Contains("diff --git") || history.Status.Length > 0 && !history.Loading && history.Rows.Count == 0);
            Assert.Equal(12, history.Rows.Count);
            Assert.Empty(history.Pending);
            Assert.True(history.Selected!.Merge);
            Assert.Equal(2, history.Files.Length);
            Assert.Contains("GetQuote", history.Patch);
            Render(window, "git-history");
            window.History.MaxHeight = 180;
            window.UpdateLayout();
            var commits = Assert.Single(Descendants(window.History).OfType<ScrollViewer>());
            Assert.Equal(ScrollUnit.Pixel, VirtualizingPanel.GetScrollUnit(window.History));
            commits.ScrollToEnd();
            Pump(() => commits.VerticalOffset > 0);
            CheckWheelUp(window.History);
            window.History.ClearValue(FrameworkElement.MaxHeightProperty);
            Assert.Contains(Descendants(window.FieldPicker).OfType<TextBlock>(), text => text.Text == "Message");
            window.FieldPicker.SelectedIndex = 1;
            Assert.Equal(CommitField.Author, history.SearchField);
            Assert.Contains("email", history.SearchHint);
            Assert.Contains(Descendants(window).OfType<CommitLanes>(), g => g.ActualWidth > 0);
            window.Search.Text = "seed";
            Pump(() => history.Selected?.Commit.Subject == "Seed the order catalog" &&
                history.Patch.Contains("# Northwind", StringComparison.Ordinal), () => history.Patch);
            Assert.Same(history.Selected, window.History.SelectedItem);
            Click(window, "□");
            Click(window, "□");
            Preview(window, Key.Enter);
            Preview(window, Key.F);
            Preview(window, Key.F5);
            Pump(() => !history.Loading);
            Preview(window, Key.Escape);
            Assert.False(window.IsVisible);
            var main = (MainWindow)owner;
            var board = (BoardViewModel)main.DataContext;
            var saved = board.Project!;
            board.Project = saved with { Path = project.Path };
            var activity = new ActivityWindow(main, board, new GitWorkspace()) { ShowActivated = false };
            try
            {
                activity.Show();
                activity.Kind.SelectedIndex = 4;
                Pump(() => activity.Reload.IsEnabled && activity.Entries.Items.Count > 0, () => activity.Status.Text);
                Assert.Contains("Git history", activity.Details.Text);
                Assert.Equal(12, activity.Entries.Items.Count);
            }
            finally
            {
                activity.Close();
                board.Project = saved;
            }
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    private static void CheckInputNames(FrameworkElement host)
    {
        host.UpdateLayout();
        var fields = Descendants(host).OfType<FrameworkElement>()
            .Where(item => item.IsVisible && item is TextBox or PasswordBox or ComboBox)
            .Where(item => item.TemplatedParent is not ComboBox).ToArray();
        Assert.NotEmpty(fields);
        foreach (var field in fields)
        {
            var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(field);
            var name = peer?.GetName();
            Assert.True(!string.IsNullOrWhiteSpace(name), $"Unnamed {field.GetType().Name} '{field.Name}' in {host.Name}");
            if (field.DataContext is IdeaPlanRow task) Assert.Contains($"task {task.Number}", name);
        }
    }

    private static void CheckPickerEscape(Window window, ComboBox picker)
    {
        Pump(() => picker.IsLoaded && picker.IsVisible);
        var original = picker.SelectedItem;
        picker.IsDropDownOpen = true;
        Assert.True(picker.IsDropDownOpen);
        var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
            0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        picker.RaiseEvent(escape);
        if (!escape.Handled)
        {
            escape.RoutedEvent = Keyboard.KeyDownEvent;
            picker.RaiseEvent(escape);
        }
        Assert.False(picker.IsDropDownOpen);
        Assert.True(window.IsVisible);
        Assert.Equal(original, picker.SelectedItem);
    }

    private static void CheckIdeas(Window window, BoardViewModel screen, Board board)
    {
        var create = ((MainWindow)window).CreateMenu;
        Assert.True(create.IsVisible);
        Assert.Contains(create.ContextMenu!.Items.OfType<MenuItem>(), b => Equals(b.Header, "New idea"));
        var editor = screen.EditIdeas();
        var confirmation = new TestDialogs();
        var ideas = new IdeaWindow(window, editor)
        {
            Dialogs = confirmation,
            WindowStartupLocation = WindowStartupLocation.Manual, Top = -30000, Left = -30000,
            ShowActivated = false, ShowInTaskbar = false
        };
        ideas.Show();
        Pump(() => !editor.Busy);
        ideas.UpdateLayout();
        var context = Descendants(ideas).OfType<Button>().Single(b => Equals(b.Content, "Context ▾"));
        context.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var menu = context.ContextMenu!;
        Assert.True(menu.IsOpen);
        menu.IsOpen = false;
        var previous = screen.Selected;
        var taskReference = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Tag, "task"));
        screen.Selected = null;
        taskReference.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Contains("Select a card", editor.Status);
        screen.Selected = previous ?? new WorkItem(screen.Project!.Id, "Context example");
        taskReference.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Contains(screen.Selected.Title, editor.Input);
        screen.Selected = previous;
        editor.Input = "";
        var report = menu.Items.OfType<MenuItem>().Single(m => Equals(m.Tag, "report"));
        report.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Pump(() => editor.Input.Contains("@report"), () => editor.Status);
        editor.Input = "";
        ideas.ArchitectSettings.IsExpanded = true;
        ideas.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(ideas),
            Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
        Assert.False(ideas.ArchitectSettings.IsExpanded);
        Assert.True(ideas.IsVisible);
        editor.Title = "Order totals in local currencies";
        ideas.Prompt.Text = "Let customers see an order total in their own currency without changing the order.";
        Click(ideas, "Send");
        Pump(() => !editor.Busy);
        Assert.Equal(2, editor.Messages.Count);
        ideas.Prompt.Text = "Use current rates. Update hourly and keep working if the feed is offline.";
        Click(ideas, "Send");
        Pump(() => !editor.Busy);
        Assert.Equal(4, editor.Messages.Count);
        var originalSize = ideas.RenderSize;
        using (var stream = new MemoryStream())
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create((BitmapSource)((MainWindow)window).HeaderLogo.Source));
            encoder.Save(stream);
            editor.Paste(stream.ToArray());
        }
        foreach (var height in new[] { 650, 600 })
        {
            ideas.Width = 960;
            ideas.Height = height;
            ideas.UpdateLayout();
            Assert.True(ideas.Chat.ViewportHeight >= 80);
            Assert.True(ideas.Prompt.ActualHeight >= 45);
        }
        Render(ideas, "compact-idea");
        editor.RemoveFileCommand.Execute(Assert.Single(editor.Files));
        ideas.Width = originalSize.Width;
        ideas.Height = originalSize.Height;
        ideas.UpdateLayout();
        ideas.ArchitectSettings.IsExpanded = true;
        ideas.UpdateLayout();
        var profile = Descendants(ideas.ArchitectSettings).OfType<ComboBox>().First();
        CheckInputNames(ideas.ArchitectSettings);
        CheckPickerEscape(ideas, profile);
        Assert.True(ideas.ArchitectSettings.IsExpanded);
        ideas.ArchitectSettings.IsExpanded = false;
        Render(ideas, "idea");
        var generate = Descendants(ideas).OfType<Button>().Single(b => Equals(b.Content, "Generate implementation plan"));
        generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(() => !editor.Busy);
        Assert.True(editor.HasPlan, editor.Status);
        Assert.Empty(board.Tasks(screen.Project!.Id));
        ideas.UpdateLayout();
        CheckInputNames(ideas.PlanScroll);
        var boxes = Descendants(ideas).OfType<CheckBox>().Where(box => box.DataContext is IdeaPlanRow).ToList();
        Assert.Equal(editor.Rows.Count, boxes.Count);
        var grant = boxes.First(box => box.IsEnabled);
        var position = grant.TranslatePoint(new Point(), ideas.PlanScroll);
        Assert.InRange(position.Y, 0, ideas.PlanScroll.ActualHeight - grant.ActualHeight);
        grant.IsChecked = true;
        Assert.True(((IdeaPlanRow)grant.DataContext).FullAccess);
        void CheckScopeLabel(string expected)
        {
            ideas.UpdateLayout();
            Assert.Contains(Descendants(ideas.RunScope).OfType<TextBlock>(), b => b.IsVisible && b.Text == expected);
        }

        CheckScopeLabel("Prepare selected run");
        Render(ideas, "idea-plan");
        Click(ideas, "Create tasks…");
        Assert.Contains("scoped run", confirmation.LastPrompt);
        ideas.RunScope.SelectedValue = "Global";
        CheckScopeLabel("Enable global scheduler");
        Click(ideas, "Create tasks…");
        Assert.Contains("Other eligible tasks", confirmation.LastPrompt);
        ideas.RunScope.SelectedValue = "Hold";
        CheckScopeLabel("Create and hold");
        Click(ideas, "Create tasks…");
        Assert.Contains("pauses automatic starts", confirmation.LastPrompt);
        Assert.Contains("Full access for task", confirmation.LastPrompt);
        Assert.Empty(board.Tasks(screen.Project.Id));
        grant.IsChecked = false;
        Assert.Empty(editor.AccessWarning);
        var approval = editor.ApproveAsync(false);
        Pump(() => approval.IsCompleted);
        Assert.True(approval.GetAwaiter().GetResult(), editor.Status);
        Assert.Equal(3, editor.Linked.Count);
        var first = editor.Linked.First();
        board.Start(first.Id);
        Pump(() => board.Tasks(first.ProjectId).Single(t => t.Id == first.Id).Stage == Stage.Review);
        board.Accept(first.Id);
        editor.RefreshProgress();
        Assert.Equal(33, editor.Progress);
        Render(ideas, "idea-tasks");
        var link = Assert.Single(Descendants(ideas).OfType<Button>(),
            b => b.DataContext is WorkItem task && task.Id == first.Id);
        link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(() => !ideas.IsVisible);
        screen.ReturnFromIdeas(ideas.LinkedTask);
        Assert.Equal(first.Id, screen.Selected?.Id);
        foreach (var task in editor.Linked.Reverse()) board.Delete(task.Id);
        screen.ReturnFromIdeas(null);
    }

    private static void CompleteOnDispatcher(Task task)
    {
        Pump(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private static T CompleteOnDispatcher<T>(Task<T> task)
    {
        Pump(() => task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }

    private static void Pump(Func<bool> ready, Func<string>? failure = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!ready() && DateTime.UtcNow < deadline)
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, () => { });
            Thread.Sleep(10);
        }
        Assert.True(ready(), failure?.Invoke());
    }

    private static void Press(CommandPalette palette, Key key) =>
        palette.Query.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(palette),
            0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static void CheckTitleBar(MainWindow window)
    {
        Assert.NotNull(System.Windows.Shell.WindowChrome.GetWindowChrome(window));
        var buttons = Descendants(window).OfType<Button>().Where(b => b.IsVisible).ToArray();
        foreach (var name in new[] { "Minimize", "Maximize", "Close", "Toggle projects" })
        {
            var button = Assert.Single(buttons, b => Equals(b.ToolTip, name));
            Assert.True(System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(button));
        }
        var toggle = buttons.Single(b => Equals(b.ToolTip, "Toggle projects"));
        var projects = Assert.Single(Descendants(window).OfType<ProjectSidebar>());
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(projects.IsVisible);
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(projects.IsVisible);
    }

    private static void CheckWritingSpace(Window window)
    {
        var fields = Descendants(window).OfType<TextBox>().Where(box => box.IsVisible && box.AcceptsReturn).ToList();
        Assert.Equal(2, fields.Count);
        Assert.All(fields, box => Assert.True(box.ActualHeight >= 190));
        var original = window.RenderSize;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        window.UpdateLayout();
        Render(window, "compact-editor");
        foreach (var box in fields)
        {
            Assert.True(box.ActualHeight >= 120);
            var text = box.Text;
            var paragraphs = string.Join(Environment.NewLine, Enumerable.Repeat(text, 80));
            box.SetCurrentValue(TextBox.TextProperty, paragraphs);
            box.ScrollToEnd();
            window.UpdateLayout();
            Assert.True(box.VerticalOffset > 0);
            Assert.Equal(paragraphs, box.Text);
            CheckWheelUp(box);
            box.SetCurrentValue(TextBox.TextProperty, text);
            box.ScrollToHome();
        }
        var save = Assert.Single(Descendants(window).OfType<Button>(),
            b => b.IsVisible && Equals(b.Content, "Create task"));
        Assert.True(save.TranslatePoint(new Point(0, save.ActualHeight), window).Y <= window.ActualHeight);
        window.Width = original.Width;
        window.Height = original.Height;
        window.UpdateLayout();
    }

    private static void Click(Window window, string label)
    {
        var button = Assert.Single(Descendants(window).OfType<Button>(),
            b => b.IsVisible && b.Content as string == label);
        Assert.True(button.IsEnabled);
        if (button.Command is { } command) command.Execute(button.CommandParameter);
        else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void CheckBrowserFeedback(StudioWindow studio)
    {
        studio.UpdateLayout();
        var web = Assert.IsType<Microsoft.Web.WebView2.Wpf.WebView2>(studio.Surface.Children[0]);
        studio.Viewport.SelectedIndex = 1;
        Assert.Equal(768, web.Width);
        studio.Viewport.SelectedIndex = 2;
        Assert.Equal(390, web.Width);
        studio.Viewport.SelectedIndex = 0;
        Assert.True(double.IsNaN(web.Width));
        Click(studio, "Layout");
        PumpPreview(() => studio.Notice.Text.StartsWith("No likely clipping"));
        Click(studio, "Pick element");
        PumpPreview(() => studio.Notice.Text.StartsWith("Click an element"));
        CompleteOnDispatcher(web.ExecuteScriptAsync("document.querySelector('button').click()"));
        PumpPreview(() => studio.FeedbackTab.IsSelected);
        Assert.Contains("Selected element", studio.Message.Text);
        Assert.Contains("button", studio.Message.Text);
        Click(studio, "Remove image");
        studio.Message.Clear();
        studio.BrowserTab.IsSelected = true;
        studio.UpdateLayout();
        CompleteOnDispatcher(web.ExecuteScriptAsync("document.querySelector('button').style.width='150vw'"));
        Click(studio, "Layout");
        PumpPreview(() => studio.FeedbackTab.IsSelected);
        Assert.Contains("Possible clipping", studio.Message.Text);
        Click(studio, "Remove image");
        studio.Message.Clear();
        studio.BrowserTab.IsSelected = true;
        studio.UpdateLayout();
    }

    private static void ExerciseBrowser(StudioWindow studio, RunSession services, string root)
    {
        using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var page = """
            <!doctype html>
            <title>Northwind</title>
            <style>body{background:#101827;color:#54dbe5;font:1rem system-ui;margin:6vw}</style>
            <main><h1>Customer lookup</h1><input id="name"><button onclick="document.querySelector('p').textContent =
             document.querySelector('input').value">Show</button><p></p></main>
            """;
        var site = Directory.CreateDirectory(Path.Combine(root, "website"));
        File.WriteAllText(Path.Combine(site.FullName, "index.html"), page);
        var profile = new Selkie.Presentation.LaunchProfile
        {
            Name = "Web", Folder = "website", Command = $"python -m http.server {port} --bind 127.0.0.1",
            Url = $"http://127.0.0.1:{port}/"
        };
        try
        {
            studio.Scenario.Text = "exists main\nfill #name|Selkie\nclick button\ntext Selkie";
            var startup = studio.LaunchPrototype([profile], [new Selkie.Presentation.LaunchProfile
            {
                Name = "Restore", Command = "Set-Content -LiteralPath 'restored.txt' -Value 'ready'"
            }]);
            PumpPreview(() => startup.IsCompleted);
            startup.GetAwaiter().GetResult();
            Assert.True(File.Exists(Path.Combine(root, "restored.txt")));
            Assert.True(studio.BrowserTab.IsSelected);
            var active = services.Find(root, profile.Name);
            Assert.NotNull(active);
            Assert.True(active.Running);
            CheckBrowserFeedback(studio);
            var bad = profile with { Name = "Bad", Command = "exit 1", Url = $"http://127.0.0.1:{ServiceGroup.Available(0)}/" };
            var failure = studio.LaunchPrototype([profile, bad], []);
            PumpPreview(() => failure.IsCompleted);
            Assert.True(failure.IsFaulted);
            Assert.IsType<InvalidOperationException>(failure.Exception!.GetBaseException());
            Assert.Same(active, services.Find(root, profile.Name));
            Assert.True(active.Running);
            var checks = studio.LaunchAndCheck(profile);
            Assert.True(studio.CancelChecks.IsVisible);
            Assert.False(studio.Pages.IsEnabled);
            PumpPreview(() => checks.IsCompleted);
            checks.GetAwaiter().GetResult();
            Assert.Contains("PASS   text Selkie", studio.Results.Text);
            Assert.True(studio.EvidenceReady, studio.Results.Text);
            studio.UpdateLayout();
            Click(studio, "Review with AI");
            Assert.Contains("PASS   text Selkie", studio.Message.Text);
            studio.UpdateLayout();
            Click(studio, "Remove image");
            studio.Message.Clear();
            studio.QaTab.IsSelected = true;
            studio.UpdateLayout();
            var screenshot = StudioWindow.BrowserTrial(profile.Url, studio.Scenario.Text, root, default);
            PumpPreview(() => screenshot.IsCompleted);
            var trial = screenshot.GetAwaiter().GetResult();
            Assert.True(trial.Passed, trial.Evidence);
            Assert.Single(Directory.GetFiles(root, "check-*.png"));
            Render(studio, "checks");
            studio.Header.Visibility = studio.Footer.Visibility = Visibility.Collapsed;
            var cancelled = studio.RunChecks();
            Assert.True(studio.CancelChecks.IsVisible);
            Assert.False(studio.Pages.IsEnabled);
            Assert.True(studio.CancelChecks.IsEnabled);
            Assert.True(studio.CheckProgress.Busy);
            studio.CancelChecks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpPreview(() => cancelled.IsCompleted);
            cancelled.GetAwaiter().GetResult();
            Assert.True(studio.Pages.IsEnabled);
            Assert.False(studio.CheckProgress.Busy);
            Assert.False(studio.CancelChecks.IsVisible);
            Assert.Equal(Visibility.Collapsed, studio.Footer.Visibility);
            studio.Header.Visibility = studio.Footer.Visibility = Visibility.Visible;
            Assert.Contains("cancelled", studio.Notice.Text);
            Assert.True(services.Find(root, profile.Name)!.Running);
            studio.Scenario.Text = "text Missing value\nclick button";
            var fail = studio.RunChecks();
            PumpPreview(() => fail.IsCompleted);
            fail.GetAwaiter().GetResult();
            Assert.Contains("FAIL   text Missing value", studio.Results.Text);
            Assert.True(studio.ReplayButton.IsEnabled);
            studio.Scenario.Text = "exists main";
            var replay = studio.ReplayFailure();
            PumpPreview(() => replay.IsCompleted);
            replay.GetAwaiter().GetResult();
            Assert.Contains("FAIL   text Missing value", studio.Results.Text);
            Assert.Equal("exists main", studio.Scenario.Text);
            Assert.DoesNotContain("click button", studio.Results.Text);
            Assert.True(studio.EvidenceReady);
            var waiting = studio.LaunchAndCheck(profile with
            {
                Name = "Waiting", Command = "Start-Sleep -Seconds 90",
                Url = $"http://127.0.0.1:{ServiceGroup.Available(0)}/"
            });
            PumpPreview(() => studio.Notice.Text.StartsWith("Waiting for the local service") || waiting.IsCompleted);
            Assert.False(waiting.IsCompleted, studio.Notice.Text);
            Assert.True(studio.CancelChecks.IsVisible);
            studio.CancelChecks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpPreview(() => waiting.IsCompleted);
            waiting.GetAwaiter().GetResult();
            Assert.Contains("cancelled", studio.Notice.Text);
            Assert.True(studio.Pages.IsEnabled);
            Assert.True(services.Find(root, "Waiting")!.Running);
        }
        finally
        {
            var shutdown = services.Shutdown();
            PumpPreview(() => shutdown.IsCompleted);
            shutdown.GetAwaiter().GetResult();
            Assert.Equal(0, services.Running);
        }
    }

    private static void PumpPreview(Func<bool> ready)
    {
        var timeout = DateTime.UtcNow.AddSeconds(35);
        while (!ready() && DateTime.UtcNow < timeout)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => frame.Continue = false;
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }
        Assert.True(ready());
    }

    private static void Render(Window window, string name)
    {
        var root = (FrameworkElement)window.Content;
        root.UpdateLayout();
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        if (window is MainWindow)
            Assert.NotNull(Assert.Single(Descendants(window).OfType<Image>(),
                i => i.Parent is not AttachmentPreview).Source);
        var output = Environment.GetEnvironmentVariable("SELKIE_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(output)) return;
        Directory.CreateDirectory(output);
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight,
            96, 96, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var context = background.RenderOpen())
            context.DrawRectangle(window.Background, null, new Rect(root.RenderSize));
        bitmap.Render(background);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(output, name + ".png"));
        encoder.Save(stream);
    }
}
