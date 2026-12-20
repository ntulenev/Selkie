using System.IO;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class RunProfileTests
{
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
            var run = new LocalRun(root.FullName, profile);
            run.Start();
            try
            {
                for (var i = 0; i < 150 && !run.Output.Contains("ok=value"); i++) await Task.Delay(100);
                Assert.Contains("ok=value", run.Output);
                Assert.Equal("http://localhost:5173", run.Url);
            }
            finally { await run.Stop(); }
            Assert.False(run.Running);
            Assert.Throws<ArgumentException>(() => new LocalRun(root.FullName, profile with { Folder = ".." }));
            Assert.Throws<ArgumentException>(() => new LocalRun(root.FullName, profile with { Url = "https://example.com" }));
        }
        finally { root.Delete(true); }
    }
}
