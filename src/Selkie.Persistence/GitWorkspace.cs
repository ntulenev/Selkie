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
        if (project.Id != item.ProjectId) throw new ArgumentException("Wrong project.");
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

    /// <inheritdoc/>
    public async Task CheckDependenciesAsync(Project project, WorkItem? recipient,
        IReadOnlyList<WorkItem> dependencies, CancellationToken token)
    {
        var root = project.Path.Value;
        var checkout = root;
        if (recipient is { Isolated: true, BaseRevision: not null } &&
            Directory.Exists(Location(project, recipient)))
        {
            await Verify(project, recipient, token);
            checkout = Location(project, recipient);
        }
        foreach (var task in dependencies)
        {
            if (task.ProjectId != project.Id || task.Stage != Stage.Done)
                throw new InvalidOperationException("Finish the prerequisites in this project first.");
            if (!task.Isolated)
            {
                if (recipient?.Isolated == true && !await Clean(root, token))
                    throw new InvalidOperationException($"Commit shared changes for '{task.Title}' before starting.");
                continue;
            }
            var path = Location(project, task);
            if (Directory.Exists(path))
            {
                await Verify(project, task, token);
                if (!await Clean(path, token))
                    throw new InvalidOperationException($"Commit and merge '{task.Title}' before continuing.");
            }
            var revision = (await Git(root, token, "rev-parse", "--verify", $"refs/heads/{task.Branch}")).Trim();
            if (!await ContainsRevision(checkout, revision, token))
                throw new InvalidOperationException(
                    $"Merge prerequisite '{task.Title}' ({task.Branch}) into {checkout} before retrying.");
        }
    }

    private static async Task<bool> Clean(string path, CancellationToken token) =>
        (await Git(path, token, "status", "--porcelain")).Length == 0;

    private static async Task<bool> ContainsRevision(string path, string revision, CancellationToken token) =>
        (await Git(path, token, "merge-base", "HEAD", revision)).Trim() == revision;

    /// <inheritdoc/>
    public async Task<GitReview> GitAsync(Project project, WorkItem item, GitAction action, GitReview? expected,
        CancellationToken token)
    {
        await Verify(project, item, token);
        var path = Location(project, item);
        var root = project.Path.Value;
        var snapshot = await Inspect();
        if (action == GitAction.Inspect) return snapshot;
        if (!item.Isolated || item.Stage != Stage.Review || item.BaseRevision == null || snapshot != expected)
            throw new InvalidOperationException("Review the current changes again before continuing.");
        switch (action)
        {
            case GitAction.Commit:
                await Git(path, token, "add", "-A", "--", ".");
                await Git(path, token, "commit", "-m", item.Title);
                break;
            case GitAction.Merge:
                if (snapshot.Target.Length == 0 ||
                    !string.IsNullOrWhiteSpace(await Git(root, token, "status", "--porcelain"))
                    || !string.IsNullOrWhiteSpace(await Git(path, token, "status", "--porcelain")))
                    throw new InvalidOperationException("Commit changes and use a clean branch before merging.");
                await Git(root, token, "merge-tree", "--write-tree", "HEAD", snapshot.Commit);
                await Git(root, token, "merge", "--no-edit", snapshot.Commit);
                break;
            case GitAction.Push:
                await Git(path, token, "push", "origin", $"{snapshot.Commit}:refs/heads/{item.Branch}");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
        return await Inspect();

        async Task<GitReview> Inspect()
        {
            var branch = (await Git(path, token, "branch", "--show-current")).Trim();
            var target = (await Git(root, token, "branch", "--show-current")).Trim();
            var commit = (await Git(path, token, "rev-parse", "HEAD")).Trim();
            var targetCommit = (await Git(root, token, "rev-parse", "HEAD")).Trim();
            var status = await Git(path, token, "status", "--short", "--untracked-files=all");
            var patch = await Git(path, token, "diff", "--no-ext-diff", "--no-textconv",
                item.BaseRevision ?? "HEAD", "--");
            var files = await Git(path, token, "ls-files", "-z", "--others", "--exclude-standard");
            var text = new System.Text.StringBuilder(status).AppendLine().Append(patch);
            var untracked = files.Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (untracked.Length > MAX_NEW_FILES)
                throw new InvalidOperationException("Too many untracked files. Review them in Git first.");
            foreach (var file in untracked)
            {
                if (text.Length > MAX_PATCH_SIZE) throw new InvalidDataException("Review this large diff in Git.");
                text.Append(await Git(path, token, "diff", "--no-index", "--no-ext-diff", "--no-textconv",
                    "--", "/dev/null", file));
            }
            if (text.Length > MAX_PATCH_SIZE) throw new InvalidDataException("Review this large diff in Git.");
            return new GitReview(path, branch, target, commit, targetCommit, text.ToString());
        }
    }

    /// <summary>
    /// Resolves the local checkout used to interpret workspace file references.
    /// </summary>
    /// <param name="project">
    /// Parent repository.
    /// </param>
    /// <param name="item">
    /// Task whose original isolation choice determines the checkout.
    /// </param>
    public static string Location(Project project, WorkItem item) => item.Isolated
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
        if (process.ExitCode != 0 && !(process.ExitCode == 1 && arguments.Contains("--no-index")))
            throw new IOException($"Git {arguments[0]} failed. {error}");
        return result;
    }

    private const int MAX_NEW_FILES = 100;
    private const int MAX_PATCH_SIZE = 2_000_000;
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(2);
}
