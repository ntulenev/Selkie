using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class ScaffoldTests
{
    [Fact]
    public async Task GeneratesRunnableProjectsWithoutOverwritingExistingFiles()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var live = Environment.GetEnvironmentVariable("SELKIE_PROFILE_SMOKE") == "1";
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
}
