using System.Diagnostics;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Runs Git with discrete arguments and verifies linked worktrees before reuse.
/// </summary>
public sealed class GitWorkspace : IGitWorkspace
{
    /// <inheritdoc/>
    public async Task<(RepositoryPath Path, string Revision)> PrepareAsync(Project project, WorkItem item,
        CancellationToken token)
    {
        var root = project.Path.Value;
        var path = Location(project, item);
        if (!item.Isolated) throw new InvalidOperationException("Task is not isolated.");
        if (!Directory.Exists(path))
        {
            if (item.BaseRevision != null) throw new DirectoryNotFoundException($"Restore the worktree at {path}.");
            await Git(root, token, "worktree", "add", "-b", item.Branch, path, "HEAD");
        }
        await Verify(project, item, token);
        var revision = item.BaseRevision ?? (await Git(path, token, "rev-parse", "HEAD")).Trim();
        return (new RepositoryPath(path), revision);
    }

    private static string Location(Project project, WorkItem item) => item.Isolated
        ? Path.Combine(Path.GetDirectoryName(project.Path.Value)!, ".selkie-worktrees", item.Id.Value.ToString("N"))
        : project.Path.Value;

    private static async Task Verify(Project project, WorkItem item, CancellationToken token)
    {
        if (project.Id != item.ProjectId) throw new ArgumentException("Wrong project.");
        if (!item.Isolated) return;
        var path = Location(project, item);
        var root = project.Path.Value;
        var common = (await Git(root, token, "rev-parse", "--path-format=absolute", "--git-common-dir")).Trim();
        var linked = (await Git(path, token, "rev-parse", "--path-format=absolute", "--git-common-dir")).Trim();
        var branch = (await Git(path, token, "branch", "--show-current")).Trim();
        var top = (await Git(path, token, "rev-parse", "--show-toplevel")).Trim();
        if (!File.Exists(Path.Combine(path, ".git")) || new RepositoryPath(top) != new RepositoryPath(path)
            || branch != item.Branch || new RepositoryPath(common) != new RepositoryPath(linked))
            throw new InvalidOperationException("The saved worktree or branch no longer matches this task.");
    }

    private static async Task<string> Git(string directory, CancellationToken token, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
        };
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Unable to start Git.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(token);
        var errors = process.StandardError.ReadToEndAsync(token);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(_timeout);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
        var result = await output;
        var error = await errors;
        if (process.ExitCode != 0) throw new IOException($"Git {arguments[0]} failed. {error}");
        return result;
    }

    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(2);
}
