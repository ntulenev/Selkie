using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Codex;
using Selkie.Models.Projects;

namespace Selkie.App.Hosting;

/// <summary>
/// Runs fixed local probes with closed input and limited time. Raw tool output never enters the board.
/// </summary>
internal sealed class LocalEnvironment : IEnvironmentProbe
{
    internal LocalEnvironment(IOptions<CodexOptions> options) => _codex = options.Value.Executable;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<HealthFinding>> InspectAsync(Project project, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var root = project.Path.Value;
        if (!Directory.Exists(root))
            return [new("Repository", "Restore the checkout or update its path in Project settings.", true)];
        var results = new List<HealthFinding>();
        var git = await Run("git", "rev-parse", "--show-toplevel");
        var valid = git != null && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(git)),
            Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase);
        results.Add(valid ? new("Git", "Working tree found.") :
            new("Git", "Install Git and select the root of a working tree.", true));
        if (project.UseWorktrees && valid)
        {
            var revision = await Run("git", "rev-parse", "--verify", "HEAD");
            var parent = Path.GetDirectoryName(root);
            var usable = parent != null && Writable(Directory.Exists(Path.Combine(parent, WORKTREES))
                ? Path.Combine(parent, WORKTREES) : parent);
            results.Add(revision == null ? new("Worktrees", "Commit a baseline before creating worktrees.", true) :
                usable ? new("Worktrees", "Base commit and writable worktree location found.") :
                new("Worktrees", "Check write permissions on the sibling worktree directory.", true));
        }
        results.Add(Writable(root) ? new("Permissions", "Temporary write and removal succeeded.") :
            new("Permissions", "Checkout is read-only. Check folder permissions before requesting edits.", Warning: true));
        results.Add(Storage(root));
        if (project.VerifyBuild || project.VerifyTests)
        {
            foreach (var tool in project.Policy.Languages.Components().SelectMany(Tools).Distinct())
            {
                if (tool.EndsWith(".cmd") || tool.EndsWith(".bat"))
                {
                    var exists = await Run(Path.Combine(Environment.SystemDirectory, "where.exe"), "$PATH:" + tool) != null;
                    results.Add(exists ? new(tool, "Found on PATH.") : new(tool, "Check PATH or configure a local wrapper.", Warning: true));
                    continue;
                }
                var version = await Run(tool, tool == "javac" ? "-version" : tool == "go" ? "version" : "--version");
                var label = tool == "dotnet" ? ".NET SDK" : tool;
                results.Add(version == null ? new(label, "Check installation and PATH.", Blocks: tool == "dotnet",
                    Warning: tool != "dotnet") : new(label, version.Split('\n')[0]));
            }
        }
        if (await Run(_codex, "--version") == null)
        {
            results.Add(new("Codex", "Install a native Codex CLI or set SELKIE_CODEX and restart Selkie.", true));
            return results;
        }
        results.Add(new("Codex", "CLI responds."));
        results.Add(await Run(_codex, "login", "status") != null
            ? new("Login", "Codex reports an active login.")
            : new("Login", "Run codex login or verify your custom provider credentials.", Warning: true));
        var command = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var marker = await Run(_codex, "sandbox", "--", command, "/d", "/c", "echo", MARKER);
        results.Add(marker == MARKER ? new("Sandbox", "A restricted command returned the expected result.") :
            new("Sandbox", "Run codex sandbox -- cmd.exe /d /c echo ok in a terminal. " +
                "Check the Windows sandbox runtime and CLI installation. Commands may require approval.",
                Blocks: project.Policy.RequireSandbox, Warning: !project.Policy.RequireSandbox));
        return results;

        async Task<string?> Run(string program, params string[] arguments)
        {
            token.ThrowIfCancellationRequested();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(_limit);
            var start = new ProcessStartInfo(program)
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = new Process { StartInfo = start };
            try
            {
                if (!process.Start()) return null;
                process.StandardInput.Close();
                var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                await Task.WhenAll(stdout, stderr);
                return process.ExitCode == 0 ? (stdout.Result.Length > 0 ? stdout.Result : stderr.Result).Trim() : null;
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                token.ThrowIfCancellationRequested();
                return null;
            }
            catch (Exception e) when (e is IOException or Win32Exception) { return null; }
        }
    }

    internal static string[] Tools(LanguageProfile p) => p.Language switch
    {
        ".NET" => ["dotnet"],
        "Java" when p.Build.StartsWith(@".\") => ["javac"],
        "Java" => ["javac", p.Preset == "Gradle" ? "gradle.bat" : "mvn.cmd"],
        "Node.js" => ["node", p.Preset == "pnpm" ? "pnpm.cmd" : "npm.cmd"],
        "Python" => [p.Preset == "uv" ? "uv" : "python"],
        "Go" => ["go"],
        "Rust" => ["cargo"],
        _ => []
    };

    private static bool Writable(string directory)
    {
        try
        {
            var path = Path.Combine(directory, $".selkie-probe-{Guid.NewGuid():N}");
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { return false; }
    }

    private static HealthFinding Storage(string path)
    {
        try
        {
            var free = new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace;
            return new("Disk space", $"{free / MIB:N0} MiB available." +
                (free < LOW_SPACE ? " Free up space before building." : ""), free == 0, free < LOW_SPACE);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return new("Disk space", "Check free space on the checkout volume manually.", Warning: true);
        }
    }

    private const string MARKER = "selkie-sandbox-ok";
    private const string WORKTREES = ".selkie-worktrees";
    private const long MIB = 1024 * 1024;
    private const long LOW_SPACE = 1024 * MIB;
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(8);
    private readonly string _codex;
}
