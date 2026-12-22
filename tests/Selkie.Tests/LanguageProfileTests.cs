using System.Text.Json;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class LanguageProfileTests
{
    [Theory]
    [InlineData("Gradle", "build/test-results/test")]
    [InlineData("Maven", "target/surefire-reports")]
    public async Task VerifiesJUnitEvidenceInNestedComponent(string preset, string reports)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var profile = LanguageCatalog.Presets.Single(p => p.Language == "Java" && p.Preset == preset) with
            {
                Folder = "apps/demo",
                Test = $"New-Item -ItemType Directory -Force '{reports}' | Out-Null; " +
                    $"Set-Content '{reports}/TEST-demo.xml' '<testsuite><testcase/></testsuite>'"
            };
            var project = new Project("Demo", new RepositoryPath(root.FullName))
            {
                VerifyTests = true,
                Policy = new ExecutionPolicy { RequireTests = true, Languages = new() { Main = profile } }
            };
            var verifier = new StackVerifier();
            await Assert.ThrowsAsync<TurnFailedException>(() => verifier.VerifyAsync(project, (_, _) => { }, default));
            root.CreateSubdirectory(profile.Folder);
            var events = new List<string>();
            await verifier.VerifyAsync(project, (_, text) => events.Add(text), default);
            Assert.Contains(events, text => text.EndsWith("passed"));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task CancellingVerificationStopsTheChildBeforeReportingSuccess()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var profile = LanguageCatalog.Presets.Single(p => p.Language == "Custom") with
            {
                Build = "Set-Content started.txt ready; Start-Sleep 60; Set-Content done.txt unexpected"
            };
            var project = new Project("Demo", new RepositoryPath(root.FullName))
            {
                VerifyBuild = true, Policy = new ExecutionPolicy { Languages = new() { Main = profile } }
            };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var running = new StackVerifier().VerifyAsync(project, (_, _) => { }, timeout.Token);
            while (!File.Exists(Path.Combine(root.FullName, "started.txt")) && !running.IsCompleted)
                await Task.Delay(20, timeout.Token);
            timeout.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
            Assert.False(File.Exists(Path.Combine(root.FullName, "done.txt")));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void DefaultsAndTemplatesPreserveProjectPolicy()
    {
        Assert.Equal(".NET", JsonSerializer.Deserialize<ExecutionPolicy>("{}")!.Languages.Main.Language);
        Assert.Equal(".NET", LanguageCatalog.Presets[0].Language);
        foreach (var profile in LanguageCatalog.Presets)
        {
            var plan = new LanguagePlan { Main = profile };
            var bytes = ProfileTemplate.Export(plan);
            Assert.Equal(profile, ProfileTemplate.Parse(bytes).Main);
            if (profile.Language != "Custom") plan.Validate(true, true);
            else Assert.Throws<ArgumentException>(() => plan.Validate(true, true));
        }
        Assert.Throws<ArgumentException>(() => ProfileTemplate.Parse("""{"Version":2,"Plan":{}}"""u8));
        Assert.Throws<JsonException>(() => ProfileTemplate.Parse("""{"Version":1,"Plan":{},"AutoCommit":true}"""u8));
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var store = new SqliteStore(Options.Create(new StorageOptions { FilePath = Path.Combine(root.FullName, "board.db") }));
            var project = new Project("Demo", new RepositoryPath(root.FullName))
                { Policy = new ExecutionPolicy { Languages = Mixed() } };
            store.Save(project);
            var saved = Assert.Single(store.Projects());
            Assert.Equal(Mixed().Components(), saved.Policy.Languages.Components());
            Assert.Contains("Java (Maven)", saved.Guidance());
            Assert.DoesNotContain("mvn.cmd", saved.Guidance());
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void ScopesChangesAndKeepsPrerequisitesWithoutSkippingUnknownPaths()
    {
        var plan = Mixed();
        plan.Validate(true, true);
        Assert.Equal(["lib", "web"], plan.Affected(["lib/a.java"]).Select(p => p.Folder));
        Assert.Equal(["lib", "web"], plan.Affected(["web/App.tsx"]).Select(p => p.Folder));
        Assert.Equal(3, plan.Affected(["README.md"]).Count);
        Assert.Equal(3, plan.Affected([]).Count);
        Assert.Equal(3, plan.Full().Affected(["lib/a.java"]).Count);
        Assert.Throws<ArgumentException>(() => (plan with { Main = plan.Main with { DependsOn = "web" } }).Validate());
    }

    [Theory]
    [InlineData("../bad")]
    [InlineData("C:/tmp")]
    [InlineData("a/./b")]
    [InlineData(".git/config")]
    [InlineData("a//b")]
    public void RejectsEscapingComponents(string folder) =>
        Assert.Throws<ArgumentException>(() => new LanguagePlan { Main = new() { Folder = folder } }.Validate());

    [Theory]
    [InlineData("Node.js", "# pass 2", true)]
    [InlineData("Node.js", "Tests:       2 passed, 2 total", true)]
    [InlineData("Python", "Ran 2 tests in 0.1s\n\nOK (skipped=2)", false)]
    [InlineData("Python", "1 passed in 0.03s", true)]
    [InlineData("Rust", "test result: ok. 0 passed; 1 ignored", false)]
    [InlineData("Go", "--- PASS: TestRate (0.00s)", true)]
    [InlineData("Custom", "success", false)]
    public void RequiresRunnerEvidence(string language, string summary, bool expected) =>
        Assert.Equal(expected, TestEvidence.Report(new LanguageProfile { Language = language }, summary, (_, _) => { }));

    [Theory]
    [InlineData("Gradle", "build/test-results/test")]
    [InlineData("Maven", "target/surefire-reports")]
    public void RejectsStaleAndUnsuccessfulJavaReports(string preset, string path)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(root.CreateSubdirectory(path).FullName, "TEST-Rates.xml");
            File.WriteAllText(file, "<testsuite><testcase/><testcase><skipped/></testcase></testsuite>");
            Assert.False(JUnitResults.Report(root.FullName, preset, DateTime.UtcNow.AddMinutes(1), (_, _) => { }));
            Assert.True(JUnitResults.Report(root.FullName, preset, DateTime.MinValue, (_, _) => { }));
            File.WriteAllText(file, "<testsuite><testcase><failure/></testcase></testsuite>");
            Assert.Throws<TurnFailedException>(() => JUnitResults.Report(root.FullName, preset, DateTime.MinValue, (_, _) => { }));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task RunsCustomChecksInOrderAndBlocksEmptyResultsAndNonzeroExit()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var custom = LanguageCatalog.Presets.Single(p => p.Language == "Custom") with
            {
                Restore = "'ready' | Set-Content state.txt", Build = "if (!(Test-Path state.txt)) { exit 1 }",
                Test = "Write-Output 'SELKIE_TESTS_PASSED=1'"
            };
            await Check(custom);
            await Assert.ThrowsAsync<TurnFailedException>(() => Check(custom with { Test = "'nothing'" }));
            await Assert.ThrowsAsync<TurnFailedException>(() => Check(custom with { Build = "exit 4" }));

            Task Check(LanguageProfile profile) => new StackVerifier().VerifyAsync(new Project("Demo", new RepositoryPath(root.FullName))
            {
                VerifyBuild = true, VerifyTests = true,
                Policy = new ExecutionPolicy { RequireTests = true, Languages = new() { Main = profile, RestoreFirst = true } }
            }, (_, _) => { }, CancellationToken.None);
        }
        finally { root.Delete(true); }
    }

    private static LanguagePlan Mixed() => new()
    {
        Main = LanguageCatalog.Presets.First(p => p.Language == "Java") with { Folder = "lib" },
        Additional =
        [
            LanguageCatalog.Presets.First(p => p.Language == "Node.js") with { Folder = "web", DependsOn = "lib" },
            LanguageCatalog.Presets.First(p => p.Language == "Go") with { Folder = "tool" }
        ],
        AffectedOnly = true
    };
}
