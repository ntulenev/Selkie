using Selkie.Abstractions;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class ScaffoldTests : IVerifier
{
    [Theory]
    [InlineData("fail")]
    [InlineData("cancel")]
    [InlineData("pass")]
    public async Task OnlyVerifiedStartersArePublishedAndSiblingFilesSurvive(string result)
    {
        var root = Directory.CreateTempSubdirectory();
        using var cancellation = new CancellationTokenSource();
        try
        {
            var sibling = Path.Combine(root.FullName, "existing.txt");
            File.WriteAllText(sibling, "unchanged");
            var destination = RepositoryPath.NewChild(root.FullName, "new-project");
            var setup = new ProjectSetup { Verify = true };
            _verify = (project, log, token) =>
            {
                Assert.Equal(cancellation.Token, token);
                Assert.True(project.VerifyBuild && project.VerifyTests && project.Policy.RequireTests);
                Assert.Equal(setup.Profile(), project.Policy.Languages.Main);
                Assert.True(File.Exists(Path.Combine(project.Path.Value, "AGENTS.md")));
                Assert.False(Path.Exists(destination.Value));
                if (result == "cancel") cancellation.Cancel();
                if (result != "fail") return;
                log("Build", "discarded prefix" + new string('.', 500) + "last error");
                throw new TurnFailedException("failed build");
            };
            var initialize = GitWorkspace.InitializeAsync(destination, cancellation.Token, setup, this);
            if (result == "cancel") await Assert.ThrowsAnyAsync<OperationCanceledException>(() => initialize);
            else if (result == "fail")
            {
                var error = await Assert.ThrowsAsync<IOException>(() => initialize);
                Assert.IsType<TurnFailedException>(error.InnerException);
                Assert.Contains("last error", error.Message);
                Assert.DoesNotContain("discarded prefix", error.Message);
            }
            else await initialize;
            Assert.Equal(result == "pass", Directory.Exists(destination.Value));
            Assert.Empty(root.EnumerateDirectories(".selkie-init-*"));
            Assert.Equal("unchanged", File.ReadAllText(sibling));
        }
        finally
        {
            foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            root.Delete(true);
        }
    }

    Task ICheckProvider.VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        _verify(project, log, token);
        return Task.CompletedTask;
    }

    [Fact]
    public Task GeneratesRunnableProjectsWithoutOverwritingExistingFiles() => GenerateAsync(false);

    [OptionalCheck("SELKIE_PROFILE_SMOKE")]
    public Task BuildsAndTestsGeneratedStarters() => GenerateAsync(true);

    private static async Task GenerateAsync(bool live)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var template in ProjectSetup.Templates)
            {
                var setup = new ProjectSetup { Template = template, Database = "PostgreSQL", Docker = true, Verify = live };
                var path = RepositoryPath.NewChild(root.FullName, Guid.NewGuid().ToString("N"));
                var git = new GitWorkspace();
                await git.InitializeAsync(path, CancellationToken.None, setup);
                Assert.Contains(template, File.ReadAllText(Path.Combine(path.Value, "AGENTS.md")));
                Assert.True(File.Exists(Path.Combine(path.Value, "compose.yaml")));
                Assert.Empty((await git.StatusAsync(path, CancellationToken.None)).Pending);
                if (live && template == ProjectSetup.Templates[0])
                {
                    var probe = Path.Combine(path.Value, "src", "Undocumented.cs");
                    File.WriteAllText(probe, "internal class Undocumented { }");
                    var output = new List<string>();
                    await Assert.ThrowsAsync<Selkie.Abstractions.TurnFailedException>(() =>
                        new StackVerifier().VerifyAsync(new Project("Check", path) { VerifyBuild = true },
                            (_, line) => output.Add(line), CancellationToken.None));
                    Assert.Contains(output, line => line.Contains("SEL001"));
                }
                await Assert.ThrowsAsync<IOException>(() => git.InitializeAsync(path, CancellationToken.None, setup));
            }
        }
        finally
        {
            foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            root.Delete(true);
        }
    }

    private Action<Project, Action<string, string>, CancellationToken> _verify = null!;
}
