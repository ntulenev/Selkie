using System.IO;
using Microsoft.Data.Sqlite;
using Selkie.App.Hosting;
using Selkie.App.Views;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class LocalStudioTests
{
    [Fact]
    public async Task StopAllDrainsDetachedLaunchersOnceAndRetriesFailedCleanup()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var session = new RunSession(new LocalRunFactory(new WindowsCredentials()));
            var first = new Selkie.Presentation.LaunchProfile
            {
                Name = "First", Command = "exit 0",
                StopCommand = "if (!(Test-Path ready)) {exit 1}; Add-Content stopped first"
            };
            var second = first with { Name = "Second", StopCommand = "Add-Content stopped second" };
            foreach (var profile in new[] { first, second })
            {
                session.Arm(root.FullName, profile, true);
                await session.Change(root.FullName, profile, true);
                await session.Find(root.FullName, profile.Name)!.Completion;
            }
            var stop = session.StopAll();
            Assert.Same(stop, session.StopAll());
            await Assert.ThrowsAsync<IOException>(() => stop);
            Assert.True(session.NeedsStop);
            Assert.Equal(0, session.ArmedCount);
            File.WriteAllText(Path.Combine(root.FullName, "ready"), "");
            await session.StopAll();
            Assert.False(session.NeedsStop);
            await session.Shutdown();
            Assert.Equal(new[] { "second", "first" }, File.ReadAllLines(Path.Combine(root.FullName, "stopped")));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task ServiceWhileNextTaskIsRunning()
    {
        var root = Directory.CreateTempSubdirectory();
        var services = new RunSession(new LocalRunFactory(new WindowsCredentials()));
        try
        {
            var profile = new Selkie.Presentation.LaunchProfile { Name = "App", Command = "Start-Sleep -Seconds 15" };
            var project = new Project("Demo", new RepositoryPath(root.FullName));
            var later = new Selkie.Models.Board.WorkItem(project.Id, "Later");
            var earlier = new Selkie.Models.Board.WorkItem(project.Id, "Earlier").Start();
            services.Observe([project], [later, earlier]);
            services.Arm(root.FullName, profile, true);
            await Task.Delay(60);
            // Snapshot insertion order differs from queue order after reprioritizing.
            services.Observe([project], [later.Start(), earlier.Complete("Done")]);
            Assert.Equal(0, services.Running);
        }
        finally
        {
            await services.Shutdown();
            root.Delete(true);
        }
    }
    [Fact]
    public async Task StopAfterProcessExit()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var profile = new Selkie.Presentation.LaunchProfile { Name = "Tool", Command = "exit 0",
                StopCommand = "Add-Content -LiteralPath 'stopped.txt' -Value 'ok'" };
            var services = new RunSession(new LocalRunFactory(new WindowsCredentials()));
            await services.Change(root.FullName, profile, true);
            await services.Find(root.FullName, profile.Name)!.Completion.WaitAsync(TimeSpan.FromSeconds(15));
            await services.Change(root.FullName, profile, false);
            await services.Change(root.FullName, profile, false);
            Assert.Single(File.ReadAllLines(Path.Combine(root.FullName, "stopped.txt")));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void ProfileNamesAgree()
    {
        var first = new Selkie.Presentation.LaunchProfile { Name = "Api", Grouped = true, Command = "exit 0" };
        var second = first with { Name = "API" };
        Selkie.Presentation.LaunchProfile.CheckName([first], first.Name);
        Assert.Throws<ArgumentException>(() => Selkie.Presentation.LaunchProfile.CheckName([first], second.Name));
        var error = Assert.Throws<ArgumentException>(() => ServiceGroup.Order([first, second]));
        Assert.Contains("duplicate service profile", error.Message);
    }

    [Theory]
    [InlineData(1.0, 1920, 1080)]
    [InlineData(1.25, 1536, 864)]
    [InlineData(1.5, 1280, 720)]
    [InlineData(2.0, 960, 540)]
    public void FitsDisplayAtDifferentScales(double scale, int width, int height)
    {
        var size = WindowBounds.LogicalSize(1920, 1080, new System.Windows.DpiScale(scale, scale));
        Assert.Equal(width, size.Width);
        Assert.Equal(height, size.Height);
    }

    [Fact]
    public void SourceSearchStopsAfterSixtyResultsAndCanBeCancelled()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            for (var index = 0; index < 220; index++)
                File.WriteAllText(Path.Combine(root.FullName, $"{index}.cs"), "subject");
            Assert.Equal(60, CommandPalette.FindCode(root.FullName, "subject", default).Length);
            Assert.Throws<OperationCanceledException>(() =>
                CommandPalette.FindCode(root.FullName, "missing", new CancellationToken(true)));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task ReviewsOnlyIgnoredBuildFoldersAndRejectsChangedContent()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = RepositoryPath.NewChild(root.FullName, "Prototype");
            await new GitWorkspace().InitializeAsync(path, default, new ProjectSetup());
            var target = Directory.CreateDirectory(Path.Combine(path.Value, "src", "obj"));
            var output = Path.Combine(target.FullName, "sample.txt");
            File.WriteAllText(output, "example");
            var snapshot = Assert.Single(await OutputReview.Discover(path.Value, default));
            Assert.Equal(7, snapshot.Bytes);
            File.WriteAllText(output, "a different file");
            await Assert.ThrowsAsync<InvalidOperationException>(() => snapshot.Recycle(path.Value, default));
            Assert.True(File.Exists(output));
            File.WriteAllText(Path.Combine(path.Value, ".gitignore"), "dist/");
            Assert.Empty(await OutputReview.Discover(path.Value, default));
            Assert.False(await GitWorkspace.IgnoredOutputAsync(path, "../bin", default));
        }
        finally
        {
            foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            root.Delete(true);
        }
    }

    [Fact]
    public void SourceEditsPreserveEncodingAndRejectStaleBinaryAndEscapingPaths()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "App.cs");
            File.WriteAllText(path, "first\r\n", new System.Text.UTF8Encoding(true));
            var editor = new SourceDocument(root.FullName, "App.cs");
            Assert.Equal("first\r\n", editor.Text);
            editor.Save("café\r\n");
            Assert.True(File.ReadAllBytes(path).AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble));
            Assert.Equal("café\r\n", File.ReadAllText(path));
            File.WriteAllText(path, "external");
            Assert.Throws<IOException>(() => editor.Save("stale"));
            Assert.Equal("external", File.ReadAllText(path));
            File.WriteAllBytes(path, [0]);
            Assert.Throws<IOException>(() => new SourceDocument(root.FullName, "App.cs"));
            Assert.Throws<ArgumentException>(() => new SourceDocument(root.FullName, "../file"));
            Assert.Throws<ArgumentException>(() => new SourceDocument(root.FullName, ".git/config"));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task LongSessionRetainsOnlyBoundedTailsOfCompletedRuns()
    {
        if (Environment.GetEnvironmentVariable("SELKIE_SESSION_STRESS") != "1") return;
        var services = new RunSession(new LocalRunFactory(new WindowsCredentials()));
        try
        {
            for (var index = 0; index < 30; index++)
            {
                var profile = new Selkie.Presentation.LaunchProfile
                {
                    Name = $"Output {index}", Command = "[Console]::WriteLine(('A' * 524288) + 'done')"
                };
                await services.Change(Path.GetTempPath(), profile, true);
                var run = services.Find(Path.GetTempPath(), profile.Name)!;
                await run.Completion.WaitAsync(TimeSpan.FromSeconds(45));
                Assert.Equal("Exit 0", run.Status);
                Assert.Contains("done", run.Output);
                Assert.Equal(64000, run.Output.Length);
            }
            Assert.Equal(24, services.Services.Count());
            Assert.Null(services.Find(Path.GetTempPath(), "Output 0"));
            Assert.NotNull(services.Find(Path.GetTempPath(), "Output 29"));
        }
        finally { await services.Shutdown(); }
    }

    [Fact]
    public void RuntimeEvidenceOnlySharesCategoriesAndFileLocations()
    {
        const string log = "Unhandled exception: secret password\n at Run in C:\\src\\Widget.cs:line 22";
        var text = RuntimeEvidence.Describe(log);
        Assert.Contains("Widget.cs:line 22", text);
        Assert.DoesNotContain("secret", text);
        Assert.Empty(RuntimeEvidence.Describe("healthy"));
        Assert.Contains("elementFromPoint", BrowserChecks.Script("visible button"));
    }

    [Fact]
    public void AllocatesIndependentServicePorts()
    {
        var plan = new LanguagePlan
        {
            Main = new() { Folder = "api" },
            Additional = [LanguageCatalog.Presets.Single(p => p.Preset == "npm") with { Folder = "web", DependsOn = "api" }]
        };
        var profiles = EnvironmentPlan.Prepare(plan, true);
        Assert.Equal(3, profiles.Count);
        Assert.NotEqual(profiles[1].Url, profiles[2].Url);
        Assert.Contains(profiles[1].Name, profiles[2].After);
        Assert.Equal(profiles, ServiceGroup.Order(profiles));
    }

    [Fact]
    public async Task TerminalRetainsSessionVariables()
    {
        using var shell = new ShellSession(Path.GetTempPath());
        await shell.Send("$value = 31");
        await shell.Send("Write-Output ($value + 19)");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!shell.Transcript().Contains("50")) await Task.Delay(100, timeout.Token);
    }

    [Fact]
    public void RestoresSQLiteTableAndRollsBackOnFailure()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var db = new DevelopmentDatabase("SQLite", path);
            db.Query("CREATE TABLE example(id INTEGER PRIMARY KEY,name TEXT)");
            db.Query("INSERT INTO example VALUES (1,'demo')");
            var name = Assert.Single(db.Tables());
            Assert.Throws<ArgumentException>(() => db.Capture("example; DROP TABLE example"));
            db.Capture(name);
            db.Query("UPDATE example SET name='changed'");
            db.Restore();
            Assert.Equal("demo", db.Query("SELECT name FROM example").Rows[0][0]);
            db.Query("ALTER TABLE example ADD COLUMN extra TEXT NOT NULL DEFAULT 'initial'");
            db.Query("CREATE TRIGGER stop_insert BEFORE INSERT ON example BEGIN SELECT RAISE(FAIL,'blocked'); END");
            Assert.Throws<SqliteException>(db.Restore);
            Assert.Single(db.Query("SELECT name FROM example").Rows.Cast<System.Data.DataRow>());
        }
        finally { File.Delete(path); }
    }
}
