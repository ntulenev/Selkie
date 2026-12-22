using Selkie.Models.Board;
using System.Diagnostics;
using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Runs selected component checks under the current Windows user with bounded output and time.
/// </summary>
public sealed class StackVerifier : IVerifier
{
    /// <inheritdoc/>
    public async Task VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        var plan = project.Policy.Languages;
        plan.Validate(project.VerifyBuild, project.VerifyTests);
        if (project.VerifyBuild || project.VerifyTests)
        {
            foreach (var component in await GitWorkspace.AffectedAsync(project, token))
            {
                log("Verification", $"{component.Folder} · {component.Language} · {component.Preset}");
                if (plan.RestoreFirst) await Run(component, component.Restore);
                if (project.VerifyBuild) await Run(component, component.Build);
                if (project.VerifyTests) await Run(component, component.Test, true);
            }
        }
        if (project.Policy.CheckPreset > 0) await Run(new LanguageProfile(), EXTRA);

        async Task Run(LanguageProfile component, string script, bool test = false)
        {
            var native = component.Language == ".NET" && script == (test ? _sdk.Test : _sdk.Build);
            var results = native && test ? Directory.CreateTempSubdirectory("selkie-results-") : null;
            try { await Execute(component, script, native, test, results); }
            finally
            {
                if (results != null)
                {
                    try { results.Delete(true); }
                    catch (IOException) { log("Tests", "Could not remove temporary test reports."); }
                }
            }
        }

        async Task Execute(LanguageProfile component, string script, bool native, bool test, DirectoryInfo? results)
        {
            token.ThrowIfCancellationRequested();
            var folder = Resolve(project.Path.Value, component.Folder);
            var command = script == EXTRA ? _checks[project.Policy.CheckPreset] :
                native ? script.Split(' ') : Shell(script);
            var label = script == EXTRA ? string.Join(" ", command) :
                native ? $"dotnet {command[1]}" : script;
            log("Verification", label);
            var start = new ProcessStartInfo(command.First())
            {
                WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
            };
            // Reusable MSBuild workers can inherit the pipes and delay EOF long after dotnet exits.
            start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
            foreach (var argument in command.Skip(1)) start.ArgumentList.Add(argument);
            if (results != null)
            {
                start.ArgumentList.Add("--logger");
                start.ArgumentList.Add("trx");
                start.ArgumentList.Add("--results-directory");
                start.ArgumentList.Add(results.FullName);
            }
            var started = DateTime.UtcNow;
            using var process = Process.Start(start) ?? throw new IOException("Could not start the verification process.");
            process.StandardInput.Close();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(_limit);
            try
            {
                var output = TailAsync(process.StandardOutput, timeout.Token);
                var errors = TailAsync(process.StandardError, timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                var text = $"{await output}{Environment.NewLine}{await errors}".Trim();
                log("Verification", text);
                if (test && results == null && process.ExitCode == 0)
                {
                    var ran = component.Language == "Java" && component.Preset is "Maven" or "Gradle"
                        ? JUnitResults.Report(folder, component.Preset, started, log)
                        : TestEvidence.Report(component, text, log);
                    if (!ran && project.Policy.RequireTests)
                        throw new TurnFailedException("No executed tests in a recognized test summary.");
                }
                if (results != null)
                {
                    var ran = Report(results, log);
                    if (!ran && project.Policy.RequireTests && process.ExitCode == 0)
                        throw new TurnFailedException("No executed tests in the test reports.");
                }
                if (process.ExitCode != 0)
                    throw new TurnFailedException(
                        $"{label} failed (exit {process.ExitCode}). See execution log.");
                log("Verification", $"{label} passed");
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                token.ThrowIfCancellationRequested();
                throw new TimeoutException($"{label} exceeded {_limit.TotalMinutes} minutes.");
            }
        }
    }

    private static string Resolve(string root, string folder)
    {
        if (folder == ".") return root;
        foreach (var leaf in folder.Split('/'))
        {
            root = RepositoryPath.NewChild(root, leaf).Value;
            if (!Directory.Exists(root) || File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
                throw new TurnFailedException($"Missing or linked component folder {folder}.");
        }
        return root;
    }

    private static string[] Shell(string command) =>
    [
        Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
        "-NoProfile", "-NonInteractive", "-Command",
        "$ErrorActionPreference='Stop'; " + command +
        "\n$ok = $?; if ($null -ne $LASTEXITCODE) { exit $LASTEXITCODE }; if (!$ok) { exit 1 }"
    ];

    internal static bool Report(DirectoryInfo folder, Action<string, string> log)
    {
        int passed = 0, failed = 0, skipped = 0;
        var settings = new System.Xml.XmlReaderSettings { MaxCharactersInDocument = REPORT_LIMIT };
        foreach (var file in folder.EnumerateFiles("*.trx"))
        {
            if (file.LinkTarget != null) throw new InvalidDataException("Test report is a link.");
            using var stream = file.OpenRead();
            using var reader = System.Xml.XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                if (reader.NodeType != System.Xml.XmlNodeType.Element || reader.LocalName != "UnitTestResult") continue;
                switch (reader.GetAttribute("outcome"))
                {
                    case "Passed": passed++; break;
                    case "NotExecuted": skipped++; break;
                    default:
                        failed++;
                        if (failed > MAX_FAILURES) break;
                        var name = reader.GetAttribute("testName");
                        using (var subtree = reader.ReadSubtree())
                        {
                            var message = System.Xml.Linq.XElement.Load(subtree).Descendants()
                                .FirstOrDefault(n => n.Name.LocalName == "Message")?.Value ?? "Unsuccessful";
                            log("Tests", $"{name} · {TextPreview.Prefix(message, MAX_DETAIL)}");
                        }
                        break;
                }
            }
        }
        log("Tests", $"Passed {passed} · Failed {failed} · Skipped {skipped}");
        if (failed > 0) throw new TurnFailedException($"{failed} unsuccessful test results.");
        if (passed == 0) log("Tests", "No executed tests reported. Check test discovery and TRX support.");
        return passed > 0;
    }

    private static async Task<string> TailAsync(StreamReader stream, CancellationToken token)
    {
        var buffer = new char[BUFFER_SIZE];
        var text = new System.Text.StringBuilder();
        while (await stream.ReadAsync(buffer.AsMemory(), token) is var length && length > 0)
        {
            text.Append(buffer, 0, length);
            if (text.Length > OUTPUT_LIMIT) text.Remove(0, text.Length - OUTPUT_LIMIT);
        }
        return text.ToString();
    }

    private static readonly LanguageProfile _sdk = new();
    private const string EXTRA = "\0extra";
    private static readonly string[][] _checks =
    [
        [], ["dotnet", "format", "--verify-no-changes"], ["go", "test", "./..."],
        ["cargo", "test", "--locked"], ["python", "-m", "unittest", "discover"]
    ];
    private const int REPORT_LIMIT = 64 * 1024 * 1024;
    private const int MAX_FAILURES = 20;
    private const int MAX_DETAIL = 2000;
    private const int BUFFER_SIZE = 4096;
    private const int OUTPUT_LIMIT = 65536;
    private static readonly TimeSpan _limit = TimeSpan.FromMinutes(15);
}
