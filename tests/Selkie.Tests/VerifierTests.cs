using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class VerifierTests
{
    [Fact]
    public async Task VerificationDoesNotLeaveReusableWorkersHoldingRedirectedPipes()
    {
        var root = Directory.CreateTempSubdirectory("selkie-check-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "Check.csproj"), """
                <Project>
                  <Target Name="Restore" />
                  <Target Name="Build">
                    <Error Condition="'$(MSBUILDDISABLENODEREUSE)' != '1'" Text="Worker reuse enabled" />
                  </Target>
                  <Target Name="VSTest" DependsOnTargets="Build" />
                </Project>
                """);
            var project = new Project("Local checks", new RepositoryPath(root.FullName))
                { VerifyBuild = true, VerifyTests = true };
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            var output = new List<string>();
            await new DotNetVerifier().VerifyAsync(project, (_, text) => output.Add(text), timeout.Token);
            Assert.Contains("dotnet build passed", output);
            Assert.Contains("dotnet test passed", output);
        }
        finally { root.Delete(true); }
    }
}
