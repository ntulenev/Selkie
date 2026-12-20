using System.Diagnostics;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Runs Git with discrete arguments and verifies linked worktrees before reuse.
/// </summary>
public sealed partial class GitWorkspace : IGitWorkspace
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
        if (!item.Isolated || item.Stage != Stage.Review || item.BaseRevision == null || !snapshot.Matches(expected))
            throw new InvalidOperationException("Review the current changes again before continuing.");
        switch (action)
        {
            case GitAction.Commit:
            case GitAction.CommitSelected:
                var dirty = snapshot.Files.Where(f => f.Pending).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
                var selected = action == GitAction.Commit ? dirty.ToArray() : expected!.SelectedPaths.ToArray();
                if (selected.Length == 0 || selected.Any(p => !dirty.Contains(p)))
                    throw new InvalidOperationException("Select pending files from the current review.");
                if ((await Git(path, token, "ls-files", "-u")).Length != 0)
                    throw new InvalidOperationException("Resolve conflicts before committing.");
                await Git(path, token, ["--literal-pathspecs", "add", "-A", "--", .. selected]);
                await Git(path, token, ["--literal-pathspecs", "commit", "--only", "-m", item.Title, "--", .. selected]);
                break;
            case GitAction.CheckMerge:
            case GitAction.Merge:
                if (snapshot.Target.Length == 0 ||
                    !string.IsNullOrWhiteSpace(await Git(root, token, "status", "--porcelain"))
                    || !string.IsNullOrWhiteSpace(await Git(path, token, "status", "--porcelain")))
                    throw new InvalidOperationException("Commit changes and use a clean branch before merging.");
                var check = await RunGit(root, token, "merge-tree", "--write-tree", "--name-only", "-z",
                    snapshot.TargetCommit, snapshot.Commit);
                if (check.ExitCode != 0)
                {
                    var conflicts = check.Output.Split('\0').Skip(1).TakeWhile(name => name.Length > 0).ToArray();
                    if (check.ExitCode != 1 || conflicts.Length == 0)
                        throw new IOException($"Merge check failed. {check.Error}");
                    return snapshot with { Conflicts = string.Join(Environment.NewLine, conflicts) };
                }
                if (action == GitAction.CheckMerge) return snapshot;
                if ((await Git(root, token, "rev-parse", "HEAD")).Trim() != snapshot.TargetCommit ||
                    (await Git(root, token, "branch", "--show-current")).Trim() != snapshot.Target)
                    throw new InvalidOperationException("The target branch changed. Refresh first.");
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
            var files = await ReadChanges(path, item.BaseRevision, token);
            var diff = string.Join("\n", files.Select(f => f.Patch));
            return new GitReview(path, branch, target, commit, targetCommit, status + "\n" + diff)
                { Files = files };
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
        var result = await RunGit(directory, token, arguments);
        if (result.ExitCode != 0 && !(result.ExitCode == 1 && arguments.Contains("--no-index")))
            throw new IOException($"Git {arguments[0]} failed. {result.Error}");
        return result.Output;
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunGit(string directory,
        CancellationToken token, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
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
        return (process.ExitCode, await output, await errors);
    }

    private const int MAX_FILES = 500;
    private const int MAX_PATCH_SIZE = 2_000_000;
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(2);
}
