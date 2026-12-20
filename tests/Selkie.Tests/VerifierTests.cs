using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class VerifierTests
{
    [Fact]
    public void ReadsExecutedAndSkippedTestsAndRejectsFailures()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var output = new List<string>();
            Assert.False(DotNetVerifier.Report(root, (_, text) => output.Add(text)));
            var file = Path.Combine(root.FullName, "suite.trx");
            File.WriteAllText(file, """
                <TestRun xmlns="urn:tests"><Results><UnitTestResult outcome="Passed"/>
                <UnitTestResult outcome="NotExecuted"/></Results></TestRun>
                """);
            Assert.True(DotNetVerifier.Report(root, (_, text) => output.Add(text)));
            Assert.Contains("Passed 1 · Failed 0 · Skipped 1", output);
            File.WriteAllText(file, """
                <UnitTestResult outcome="Failed" testName="Example"><Message>Mismatch</Message></UnitTestResult>
                """);
            Assert.Throws<Selkie.Abstractions.TurnFailedException>(() =>
                DotNetVerifier.Report(root, (_, text) => output.Add(text)));
            Assert.Contains("Example · Mismatch", output);
        }
        finally { root.Delete(true); }
    }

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
