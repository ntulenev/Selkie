using Selkie.App.Hosting;
using System.IO;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class RunProfileTests
{
    [Fact]
    public async Task StartsOnlyForNewReviewedAttemptsOnTheArmedCheckout()
    {
        var root = Directory.CreateTempSubdirectory();
        var session = new RunSession(new LocalRunFactory(new WindowsCredentials()));
        try
        {
            var project = new Project("Demo", new RepositoryPath(root.FullName));
            var item = new WorkItem(project.Id, "One").Start();
            var profile = new LaunchProfile { Command = "'approved'" };
            session.Observe([project], [item]);
            var reviewed = item.Complete("done");
            session.Observe([project], [reviewed]);
            Assert.Empty(session.Services);
            session.Arm(root.FullName, profile, true);
            var history = new WorkItem(project.Id, "Older").Start().Complete("historical").Accept();
            await Task.Delay(20);
            session.Arm(root.FullName, profile, true);
            session.Observe([project], [history, reviewed]);
            Assert.Empty(session.Services);
            session.Observe([project], [reviewed.Accept()]);
            session.Observe([project], [reviewed]);
            Assert.Empty(session.Services);
            var next = new WorkItem(project.Id, "Two").Start();
            await Task.Delay(20);
            session.Observe([project], [reviewed, next]);
            session.Observe([project], [reviewed, next.Complete("OK")]);
            var service = Assert.Single(session.Services);
            await service.Completion.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Contains("approved", service.Output);
            session.DisarmAll();
            Assert.Equal(0, session.ArmedCount);
        }
        finally
        {
            await session.Shutdown();
            root.Delete(true);
        }
    }

    [Fact]
    public async Task DetectLaunchAndStop()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "web"));
            File.WriteAllText(Path.Combine(root.FullName, "web", "index.html"), "");
            var profile = Assert.Single(CheckoutFiles.Detect(root.FullName)) with
            {
                Url = "", Variables = "SAMPLE=ok=value",
                Command = "'http://localhost:5173/'; $env:SAMPLE; Start-Sleep 30"
            };
            var run = new LocalRun(root.FullName, profile, new WindowsCredentials());
            run.Start();
            try
            {
                for (var i = 0; i < 150 && !run.Output.Contains("ok=value"); i++) await Task.Delay(100);
                Assert.Contains("ok=value", run.Output);
                Assert.Equal("http://localhost:5173", run.Url);
                IRunSession services = new RunSession(new LocalRunFactory(new WindowsCredentials()));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    services.ReadyAsync(run, new CancellationToken(true)));
                Assert.True(run.Running);
            }
            finally { await run.Stop(); }
            Assert.False(run.Running);
            Assert.Throws<ArgumentException>(() => new LocalRun(root.FullName, profile with { Folder = ".." }, new WindowsCredentials()));
            var external = profile with { Url = "https://example.com" };
            Assert.Throws<ArgumentException>(() => new RunSession(new LocalRunFactory(new WindowsCredentials())).Validate(root.FullName, external));
        }
        finally { root.Delete(true); }
    }
}
