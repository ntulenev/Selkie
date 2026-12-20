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
            var project = new Project("Smoke", new RepositoryPath(folder.FullName));
            using var logs = new LoggerFactory();
            var agent = new CodexAgent(Options.Create(new CodexOptions()), logs.CreateLogger<CodexAgent>());
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            string? thread = null;
            const string title = "Use no tools. Reply with only the number printed by this C# source.";
            var task = new WorkItem(project.Id, title).Edit(title,
                await File.ReadAllTextAsync(Path.Combine(folder.FullName, "Program.cs")), Priority.Normal).Start();
            var attempt = new Attempt(project, task, id => thread = id, (_, _) => { },
                (_, _) => throw new InvalidOperationException("Unexpected prompt. No approval granted."));
            Assert.Contains("12345", await agent.ExecuteAsync(attempt, timeout.Token));
            Assert.False(string.IsNullOrWhiteSpace(thread));
            var original = thread;
            var resumed = task.Attach(thread!).Complete("12345")
                .RequestChanges("Repeat your last answer. Do not use any tools.");
            Assert.Contains("12345", await agent.ExecuteAsync(attempt with { Item = resumed }, timeout.Token));
            Assert.Equal(original, thread);
            var planning = Attempt.Analysis(project,
                "Plan a single task to document this sample. Reply only with a JSON array containing " +
                "one object with a title. Do not use tools.");
            var response = await agent.ExecuteAsync(planning, timeout.Token);
            Assert.Contains("title", response, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            folder.Delete(true);
        }
    }

}
