using System.IO;
using Selkie.App.Hosting;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace Selkie.Desktop.Tests;

public sealed class LanguageProfileTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(".NET", "", "dotnet")]
    [InlineData("Java", "Gradle", "javac gradle.bat")]
    [InlineData("Java", "Maven", "javac mvn.cmd")]
    [InlineData("Node.js", "pnpm", "node pnpm.cmd")]
    [InlineData("Node.js", "npm", "node npm.cmd")]
    [InlineData("Python", "uv", "uv")]
    [InlineData("Python", "pytest", "python")]
    [InlineData("Rust", "", "cargo")]
    [InlineData("Go", "", "go")]
    [InlineData("Custom", "", "")]
    public void ReadinessUsesTheSelectedLanguageAndPackageManager(string language, string preset, string expected)
    {
        var profile = LanguageCatalog.Presets.First() with { Language = language, Preset = preset, Build = "build" };
        Assert.Equal(expected, string.Join(" ", LocalEnvironment.Tools(profile)));
        if (language == "Java")
            Assert.Equal(["javac"], LocalEnvironment.Tools(profile with { Build = @".\wrapper" }));
    }

    [Fact]
    public void DetectsNestedLaunchProfilesAndHandlesDamagedSettings()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var name in new[] { "local.slnx", "compose.yaml", "index.html", "package.json" })
                File.WriteAllText(Path.Combine(root.FullName, name), "");
            var api = root.CreateSubdirectory("api");
            File.WriteAllText(Path.Combine(api.FullName, "Rates.csproj"), "");
            var path = Path.Combine(api.CreateSubdirectory("Properties").FullName, "launchSettings.json");
            File.WriteAllText(path, """
                {"profiles":{
                    "Dev's API":{"commandName":"Project","applicationUrl":"invalid;http://localhost:5003"},
                    "Worker":{"commandName":"Project"},
                    "Other":{"commandName":"IISExpress"},
                    "Incomplete":{}
                }}
                """);
            var detected = CheckoutFiles.Detect(root.FullName).ToArray();
            Assert.Contains(detected, p => p.Url == "http://localhost:5003" && p.Command.Contains("Dev''s API"));
            Assert.Contains(detected, p => p.Name.EndsWith("Worker") && p.Url == "" && p.Folder == "api");
            Assert.Contains(detected, p => p.Command.StartsWith("npm.cmd"));
            Assert.Contains(detected, p => p.Command.StartsWith("dotnet build"));
            Assert.Contains(detected, p => p.Command.StartsWith("python"));
            Assert.Contains(detected, p => p.StopCommand == "docker compose stop");
            Assert.Equal(7, detected.Length);
            foreach (var invalid in new[] { "{}", "{", "[]", new string('x', 300000) })
            {
                File.WriteAllText(path, invalid);
                Assert.Equal(5, CheckoutFiles.Detect(root.FullName).Count());
            }
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void DetectsMultipleToolchainsWithoutExecutingCheckoutCode()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var path in new[] { "pom.xml", "mvnw.cmd", "ui/package.json", "ui/pnpm-lock.yaml",
                "svc/build.gradle.kts", "svc/gradlew.bat", "jobs/uv.lock", "node_modules/x/package.json" })
            {
                var file = Path.Combine(root.FullName, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "echo nope > ran.txt");
            }
            var found = LanguageDetection.Detect(root.FullName).ToList();
            Assert.Equal(4, found.Count);
            Assert.Contains(found, p => p.Folder == "ui" && p.Preset == "pnpm");
            Assert.Contains(found, p => p.Build == @".\mvnw.cmd compile");
            Assert.Contains(found, p => p.Test == @".\gradlew.bat test --rerun-tasks");
            Assert.Contains(found, p => p.Preset == "uv");
            Assert.False(File.Exists(Path.Combine(root.FullName, "ran.txt")));
        }
        finally { root.Delete(true); }
    }

    [OptionalCheck("SELKIE_TREE_SITTER_TEST")]
    public async Task UsesConfiguredTreeSitterGrammarWhenEnabled()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var profile = LanguageCatalog.Presets.Single(p => p.Preset == "pytest") with { Symbols = "tree-sitter" };
            var file = Path.Combine(root.FullName, "rates.py");
            File.WriteAllText(file, "def get_rates(): pass\n");
            var symbols = await SymbolSession.ReadAsync(root.FullName, profile, file, CancellationToken.None);
            Assert.Contains("get_rates", symbols);
        }
        finally { root.Delete(true); }
    }

    [OptionalCheck("SELKIE_PROFILE_SMOKE")]
    public Task RunsRealPytestChecks() => RunProfileAsync("pytest");

    [OptionalCheck("SELKIE_PROFILE_SMOKE")]
    public Task RunsRealNpmChecks() => RunProfileAsync("npm");

    [OptionalCheck("SELKIE_PROFILE_SMOKE")]
    public Task RunsRealGoChecks() => RunProfileAsync("Go modules");

    [OptionalCheck("SELKIE_PROFILE_SMOKE")]
    public Task RunsRealMavenChecks() => RunProfileAsync("Maven");

    [OptionalCheck("SELKIE_PROFILE_SMOKE")]
    public Task RunsRealCargoChecks() => RunProfileAsync("Cargo");

    private async Task RunProfileAsync(string preset)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            switch (preset)
            {
                case "pytest":
                    Write("test_demo.py", "def test_profile():\n    assert 1 + 1 == 2\n");
                    Write("requirements.txt", "");
                    break;
                case "npm":
                    Write("package.json", """
                        {"scripts":{"build":"node --check app.test.js","test":"node --test --test-reporter=tap"}}
                        """);
                    Write("app.test.js", "require('node:test')('profile', () => {});");
                    break;
                case "Go modules":
                    Write("go.mod", "module example.com/demo\n\ngo 1.22\n");
                    Write("main.go", "package main\nfunc main() {}\n");
                    Write("main_test.go", "package main\nimport \"testing\"\nfunc TestProfile(t *testing.T) {}\n");
                    break;
                case "Maven":
                    Write("pom.xml", """
                        <project><modelVersion>4.0.0</modelVersion><groupId>example</groupId>
                        <artifactId>demo</artifactId><version>1.0</version>
                        <properties><maven.compiler.release>17</maven.compiler.release></properties>
                        <dependencies><dependency><groupId>junit</groupId><artifactId>junit</artifactId>
                        <version>4.13.2</version><scope>test</scope></dependency></dependencies></project>
                        """);
                    Write("src/test/java/ProfileTest.java", "public class ProfileTest { @org.junit.Test public void profile() {} }");
                    break;
                case "Cargo":
                    Write("Cargo.toml", "[package]\nname=\"demo\"\nversion=\"0.1.0\"\nedition=\"2021\"\n");
                    Write("src/lib.rs", "#[test] fn profile() { assert_eq!(1 + 1, 2); }");
                    break;
            }
            var profile = Assert.Single(LanguageDetection.Detect(root.FullName));
            Assert.Equal(preset, profile.Preset);
            var project = new Project("Demo", new RepositoryPath(root.FullName))
            {
                VerifyBuild = true, VerifyTests = true,
                Policy = new ExecutionPolicy { RequireTests = true, Languages = new() { Main = profile } }
            };
            await new StackVerifier().VerifyAsync(project, (area, message) => output.WriteLine($"{area} {message}"),
                CancellationToken.None);
            if (preset == "pytest")
            {
                var symbols = await SymbolSession.ReadAsync(root.FullName, profile with { Symbols = "jedi-language-server" },
                    Path.Combine(root.FullName, "test_demo.py"), CancellationToken.None);
                Assert.Contains("test_profile", symbols);
            }
        }
        finally { root.Delete(true); }

        void Write(string name, string content)
        {
            var file = Path.Combine(root.FullName, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }
    }
}
