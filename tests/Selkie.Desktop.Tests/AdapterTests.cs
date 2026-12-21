using System.IO;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.App.Hosting;
using Selkie.Codex;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class AdapterTests
{
    [Fact]
    public async Task BoardPortsAndProcessAdaptersShareTheirRegisteredOwners()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var container = Composition.Build(Path.Combine(root.FullName, "board.db"));
            container.GetRequiredService<IStartupValidator>().Validate();
            var board = container.GetRequiredService<IBoard>();
            foreach (var port in new[] { typeof(IBoardQueries), typeof(IProjectCommands), typeof(ITaskCommands),
                typeof(IScheduling), typeof(IProjectMemory), typeof(IIdeaPlanning), typeof(IRepositoryOperations) })
                Assert.Same(board, container.GetRequiredService(port));
            Assert.Same(container.GetRequiredService<IBoardStore>(), container.GetRequiredService<ILogRetention>());
            Assert.Same(container.GetRequiredService<IGitWorkspace>(), container.GetRequiredService<IGitHistory>());
            Assert.Same(container.GetRequiredService<ICodingAgent>(), container.GetRequiredService<IModelCatalog>());
            Assert.Same(container.GetRequiredService<IVerifier>(), container.GetRequiredService<ICheckProvider>());
            Assert.IsType<RunSession>(container.GetRequiredService<IRunSession>());
            Assert.IsType<LocalRunFactory>(container.GetRequiredService<ILocalRunFactory>());
            Assert.IsType<WorkspaceArchive>(container.GetRequiredService<IWorkspaceArchive>());
            Assert.IsType<LocalEnvironment>(container.GetRequiredService<IEnvironmentProbe>());
            Assert.NotNull(container.GetRequiredService<IBoardScreen>());
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task RejectsRelativeDatabasePathAtStartup()
    {
        await using var container = Composition.Build("relative.db");
        Assert.Throws<OptionsValidationException>(() => container.GetRequiredService<IStartupValidator>().Validate());
    }

    [Fact]
    public async Task EnvironmentChecksDistinguishMissingAndInitializedCheckouts()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = RepositoryPath.NewChild(root.FullName, "Checkout");
            var project = new Project("Probe", path) { VerifyBuild = true, UseWorktrees = true };
            var probe = new LocalEnvironment(Options.Create(new CodexOptions { Executable = Peer }));
            Assert.True(Assert.Single(await probe.InspectAsync(project, default)).Blocks);
            await new GitWorkspace().InitializeAsync(path, default);
            var results = await probe.InspectAsync(project, default);
            foreach (var name in new[] { "Git", "Worktrees", "Permissions", ".NET SDK", "Codex", "Login", "Sandbox" })
            {
                var check = Assert.Single(results, finding => finding.Name == name);
                Assert.False(check.Blocks || check.Warning, name);
            }
            var missing = new LocalEnvironment(Options.Create(new CodexOptions
                { Executable = Path.Combine(root.FullName, "missing.exe") }));
            Assert.Contains(await missing.InspectAsync(project, default), f => f.Name == "Codex" && f.Blocks);
        }
        finally
        {
            foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            root.Delete(true);
        }
    }

    [Fact]
    public async Task DiscoveryTurnAndInvalidResponseUseIndependentProcesses()
    {
        using var logs = new LoggerFactory();
        var agent = Agent(logs);
        var models = await agent.ListAsync(default);
        Assert.Equal("offline", Assert.Single(models).Id);
        string? thread = null;
        Assert.Equal("Local result", await agent.ExecuteAsync(Job("normal-test", id => thread = id), default));
        Assert.Equal("a", thread);
        await Assert.ThrowsAnyAsync<JsonException>(() => agent.ExecuteAsync(Job("invalid-test", _ => { }), default));
    }

    [Fact]
    public async Task ScopesCompletionToActiveTurnAndSurfacesFailureAndProgress()
    {
        using var logs = new LoggerFactory();
        var agent = Agent(logs);
        var limits = 0;
        var entries = new List<string>();
        var job = Job("limits-test", _ => { }) with
        {
            Limits = _ => limits++,
            Log = (_, text) => entries.Add(text),
            Progress = (source, text, context) =>
            {
                Assert.Equal("a", context.ThreadId);
                Assert.Equal("b", context.TurnId);
                Assert.Equal("Standard", context.Role);
                entries.Add($"{source} {text}");
            }
        };
        var failed = await Assert.ThrowsAsync<TurnFailedException>(() => agent.ExecuteAsync(job, default));
        Assert.Equal("offline", failed.Message);
        Assert.Equal(2, limits);
        Assert.Contains("temporary failure", entries);
        Assert.Contains("Files file.cs", entries);
        Assert.Contains(entries, e => e.Contains("exit 1"));
        var interrupted = await Assert.ThrowsAsync<TurnFailedException>(() =>
            agent.ExecuteAsync(Job("interrupted-test", _ => { }), default));
        Assert.Equal("Turn interrupted", interrupted.Message);
    }

    [Fact]
    public async Task CancelsAnActiveTurnAndCanStartAgain()
    {
        using var logs = new LoggerFactory();
        var agent = Agent(logs);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var started = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => agent.ExecuteAsync(Job("wait-test", _ =>
        {
            started = true;
            timeout.CancelAfter(TimeSpan.FromMilliseconds(400));
        }), timeout.Token));
        Assert.True(started);
        Assert.Equal("Local result", await agent.ExecuteAsync(Job("normal-test", _ => { }), default));
    }

    [Theory]
    [InlineData("normal", "Café\nRun", ".cs", "csharp")]
    [InlineData("normal", "Café\nRun", ".kt", "kotlin")]
    [InlineData("normal", "Café\nRun", ".py", "python")]
    [InlineData("normal", "Café\nRun", ".ts", "typescript")]
    [InlineData("normal", "Café\nRun", ".tsx", "typescriptreact")]
    [InlineData("normal", "Café\nRun", ".js", "javascript")]
    [InlineData("normal", "Café\nRun", ".mjs", "javascript")]
    [InlineData("normal", "Café\nRun", ".cjs", "javascript")]
    [InlineData("normal", "Café\nRun", ".go", "go")]
    [InlineData("empty", "", ".rs", "rust")]
    [InlineData("rejected", null, ".jsx", "javascriptreact")]
    [InlineData("invalid", null, ".py", "python")]
    public async Task FramedSymbolQueriesHandleUnicodeAndServerFaults(string mode, string? expected,
        string extension, string language)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(root.FullName, "draft" + extension);
            await File.WriteAllTextAsync(file, "// Café " + language);
            var profile = new LanguageProfile { Symbols = $"\"{Peer}\" symbols {mode}" };
            var read = SymbolSession.ReadAsync(root.FullName, profile, file, default);
            if (expected == null) await Assert.ThrowsAsync<IOException>(() => read);
            else Assert.Equal(expected, await read);
        }
        finally { root.Delete(true); }
    }

    private static CodexAgent Agent(ILoggerFactory logs) => new(
        Options.Create(new CodexOptions { Executable = Peer }), logs.CreateLogger<CodexAgent>());

    private static Attempt Job(string title, Action<string> thread)
    {
        var project = new Project("Probe", new RepositoryPath(Path.GetTempPath()));
        return new Attempt(project, new WorkItem(project.Id, title).Start(), thread, (_, _) => { },
            (_, _) => throw new InvalidOperationException());
    }

    private static string Peer => Path.ChangeExtension(typeof(TestPeer).Assembly.Location, ".exe");
}
