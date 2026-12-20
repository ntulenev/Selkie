using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Xunit;

namespace Selkie.Tests;

public sealed class CodexSmokeTests
{
    [LiveCodex]
    public async Task RunsAndResumesInDisposableRepository()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-smoke-");
        try
        {
            var start = new ProcessStartInfo("git", "init -q") { WorkingDirectory = folder.FullName };
            using var git = Process.Start(start);
            await git!.WaitForExitAsync();
            Assert.Equal(0, git.ExitCode);
            await File.WriteAllTextAsync(Path.Combine(folder.FullName, "Program.cs"), "Console.WriteLine(12345);");
            var project = new Project { Name = "Smoke", Path = folder.FullName };
            using var logs = new LoggerFactory();
            var agent = new CodexAgent(Options.Create(new CodexOptions()), logs.CreateLogger<CodexAgent>());
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            string? thread = null;
            var task = new WorkItem
            {
                ProjectId = project.Id,
                Title = "Use no tools. Reply with only the number printed by this C# source.",
                Description = await File.ReadAllTextAsync(Path.Combine(folder.FullName, "Program.cs"))
            };
            var attempt = new Attempt(project, task, id => thread = id, (_, _) => { },
                (_, _) => throw new InvalidOperationException("Unexpected prompt. No approval granted."));
            Assert.Contains("12345", await agent.ExecuteAsync(attempt, timeout.Token));
            Assert.False(string.IsNullOrWhiteSpace(thread));
            var original = thread;
            var resumed = task with { ThreadId = thread, Title = "Repeat your last answer. Do not use any tools." };
            Assert.Contains("12345", await agent.ExecuteAsync(attempt with { Item = resumed }, timeout.Token));
            Assert.Equal(original, thread);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private sealed class LiveCodexAttribute : FactAttribute
    {
        public LiveCodexAttribute()
        {
            if (Environment.GetEnvironmentVariable("SELKIE_LIVE") != "1")
                Skip = "Set SELKIE_LIVE=1 to run two authenticated Codex turns.";
        }
    }
}
