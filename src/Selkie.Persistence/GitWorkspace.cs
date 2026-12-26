using System.Diagnostics;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Runs Git with discrete arguments and verifies linked worktrees before reuse.
/// </summary>
public sealed partial class GitWorkspace : IGitWorkspace, IGitHistory
{
    /// <summary>
    /// Uses the built-in pull request provider.
    /// </summary>
    public GitWorkspace() : this(new PullRequests()) { }

    /// <summary>
    /// Uses the configured pull request adapter.
    /// </summary>
    /// <param name="pulls">
    /// Remote recognition and draft operations.
    /// </param>
    public GitWorkspace(IPullRequestProvider pulls) => _pulls = pulls;

    /// <inheritdoc/>
    public async Task<string?> FingerprintAsync(RepositoryPath path, CancellationToken token)
    {
        try
        {
            var root = path.Value;
            var state = await Git(root, token, "status", "--porcelain=v1", "--branch", "-z", "-uall");
            var head = await Git(root, token, "rev-parse", "HEAD");
            var index = await Git(root, token, "diff", "--cached", "--raw", "--no-abbrev", "-z");
            var others = await Git(root, token, "ls-files", "-z", "--others", "--exclude-standard");
            var changed = await Git(root, token, "diff", "HEAD", "--name-only", "-z");
            var names = (others + changed).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (names.Length > MAX_FILES) return null;
            var hashes = new System.Text.StringBuilder();
            foreach (var name in names)
            {
                var file = new FileInfo(Path.Combine(root, name));
                if (file.LinkTarget != null || Directory.Exists(file.FullName)) return null;
                if (!file.Exists) continue;
                await using var stream = file.OpenRead();
                var hash = await System.Security.Cryptography.SHA256.HashDataAsync(stream, token);
                hashes.Append(Convert.ToHexString(hash));
            }
            var input = System.Text.Encoding.UTF8.GetBytes(head + state + index + others + changed + hashes);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or TimeoutException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<string[]> IndexAsync(RepositoryPath path, CancellationToken token) =>
        (await Git(path.Value, token, "ls-files", "-z", "--cached")).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    /// <inheritdoc/>
    public async Task<(RepositoryPath Path, string Revision)> PrepareAsync(Project project, WorkItem item,
        CancellationToken token)
    {
        if (project.Id != item.ProjectId) throw new ArgumentException("Wrong project.");
        var root = project.Path.Value;
        var path = Location(project, item);
        if (!item.Isolated) throw new InvalidOperationException("Task is not isolated.");
        if (item.Attempt == 1 && project.Policy.AutoCommit && Directory.Exists(path))
            throw new InvalidOperationException("Auto-commit requires a newly created worktree.");
        if (!Directory.Exists(path))
        {
            if (item.BaseRevision == null)
                await Git(root, token, "worktree", "add", "-b", item.Branch, path, "HEAD");
            else
            {
                await MergedBranch(root, item, token);
                await Git(root, token, "worktree", "add", path, item.Branch);
            }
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
            if (task.BaseRevision == null) throw new InvalidOperationException("Missing task base revision.");
            if (Directory.Exists(path))
            {
                await Verify(project, task, token);
                if (!await Clean(path, token))
                    throw new InvalidOperationException($"Commit and merge '{task.Title}' before continuing.");
            }
            var revision = (await Git(root, token, "rev-parse", "--verify", $"refs/heads/{task.Branch}")).Trim();
            if (!Directory.Exists(path)) await MergedBranch(root, task, token);
            if (!await ContainsRevision(checkout, revision, token))
                throw new InvalidOperationException(
                    $"Merge prerequisite '{task.Title}' ({task.Branch}) into {checkout} before retrying.");
        }
    }

    private static async Task<bool> Clean(string path, CancellationToken token) =>
        (await Git(path, token, "--no-optional-locks", "status", "--porcelain", "--untracked-files=normal")).Length == 0;

    private static async Task<bool> ContainsRevision(string path, string revision, CancellationToken token) =>
        (await Git(path, token, "merge-base", "HEAD", revision)).Trim() == revision;

    /// <inheritdoc/>
    public async Task<GitReview> GitAsync(Project project, WorkItem item, GitAction action, GitReview? expected,
        CancellationToken token)
    {
        var path = Location(project, item);
        var root = project.Path.Value;
        if (item.ProjectId != project.Id) throw new ArgumentException("Wrong project.");
        var origin = item.Isolated ? await RunGit(root, token, "remote", "get-url", "origin") : default;
        var repository = item.Isolated && origin.ExitCode == 0 ? _pulls.Identify(origin.Output) : null;
        if (action is GitAction.Inspect or GitAction.PullStatus && item.Isolated && item.BaseRevision != null &&
            !Directory.Exists(path))
        {
            var revision = await MergedBranch(root, item, token);
            var target = (await Git(root, token, "branch", "--show-current")).Trim();
            var removed = new GitReview(path, item.Branch, target, revision, "", "")
                { Removed = true, Repository = repository };
            if (action == GitAction.Inspect) return removed;
            if (!removed.Matches(expected)) throw new InvalidOperationException("Refresh the branch first.");
            return await _pulls.QueryAsync(removed, null, Gh);
        }
        await Verify(project, item, token);
        var snapshot = await Inspect();
        if (action == GitAction.Inspect) return snapshot;
        var acceptedAction = item.Stage == Stage.Done && action is GitAction.Cleanup or GitAction.PullStatus;
        if (!item.Isolated || item.Stage != Stage.Review && !acceptedAction ||
            item.BaseRevision == null || !snapshot.Matches(expected))
            throw new InvalidOperationException("Review the current changes again before continuing.");
        switch (action)
        {
            case GitAction.PullStatus:
                return await _pulls.QueryAsync(snapshot, null, Gh);
            case GitAction.CreatePull:
                if (repository == null || snapshot.Target.Length == 0 || !await Clean(path, token))
                    throw new InvalidOperationException("Commit your changes and select a GitHub origin first.");
                var remote = await Git(root, token, "ls-remote", "--heads", "origin", $"refs/heads/{item.Branch}");
                if (!remote.StartsWith(snapshot.Commit + "\t", StringComparison.Ordinal))
                    throw new InvalidOperationException("Push the reviewed branch before creating a draft PR.");
                return await _pulls.QueryAsync(snapshot, item.Title, Gh);
            case GitAction.RestoreSelected:
                if (expected!.SelectedPaths.Count != 1)
                    throw new InvalidOperationException("Choose one tracked text file to restore.");
                var restore = expected.SelectedPaths.Single();
                if (!snapshot.Files.Any(f => f.Path == restore && f.CanAutoCommit) ||
                    (await Git(path, token, "--literal-pathspecs", "diff", "--cached", "--name-only", "--", restore)).Length != 0)
                    throw new InvalidOperationException("Restore only unstaged changes to a tracked source file.");
                await Git(path, token, "--literal-pathspecs", "restore", "--worktree", "--", restore);
                break;
            case GitAction.Commit:
            case GitAction.CommitSelected:
                var dirty = snapshot.Files.Where(f => f.Pending).Select(f => f.Path).ToHashSet(StringComparer.Ordinal);
                var selected = action == GitAction.Commit ? dirty.ToArray() : expected!.SelectedPaths.ToArray();
                if (selected.Length == 0 || selected.Any(p => !dirty.Contains(p)))
                    throw new InvalidOperationException("Select pending files from the current review.");
                RequireFileSelection(path, dirty, selected);
                if (snapshot.Files.Any(f => f.PartiallyStaged && selected.Contains(f.Path, StringComparer.Ordinal)))
                    throw new InvalidOperationException(
                        "Review partially staged files in Git. Commit or unstage those changes before continuing.");
                if ((await Git(path, token, "ls-files", "-u")).Length != 0)
                    throw new InvalidOperationException("Resolve conflicts before committing.");
                await CommitPathsAsync(snapshot, item.Title, selected, token);
                break;
            case GitAction.Cleanup:
                if (!snapshot.CanCleanup || expected?.CanCleanup != true ||
                    (await Git(path, token, "status", "--porcelain", "--ignored", "--untracked-files=all")).Length != 0)
                    throw new InvalidOperationException(
                        "Keep the worktree until merged and clean, including ignored files.");
                if (await MergedBranch(root, item, token) != snapshot.Commit)
                    throw new InvalidOperationException("The merged branch has changed. Refresh first.");
                await Git(root, token, "worktree", "remove", "--", path);
                return snapshot with { Removed = true, CanCleanup = false, Files = [], Diff = "", TargetCommit = "" };
            case GitAction.CheckMerge:
            case GitAction.Merge:
                RequireTarget(project, snapshot.Target);
                if (project.Policy.FastForwardOnly &&
                    (await Git(root, token, "merge-base", snapshot.TargetCommit, snapshot.Commit)).Trim()
                    != snapshot.TargetCommit)
                    throw new InvalidOperationException("Fast-forward required. Update the task branch and review again.");
                if (snapshot.Target.Length == 0 ||
                    !await Clean(root, token) || !await Clean(path, token))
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
                await Git(root, token, "merge", project.Policy.FastForwardOnly ? "--ff-only" : "--no-edit",
                    snapshot.Commit);
                break;
            case GitAction.Push:
                await Git(path, token, "push", "origin", $"{snapshot.Commit}:refs/heads/{item.Branch}");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
        return await Inspect();

        async Task<string> Gh(string[] arguments)
        {
            try
            {
                var response = await Run("gh", root, token, arguments);
                if (response.ExitCode != 0) throw new IOException($"GitHub CLI failed. {response.Error}");
                return response.Output;
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                throw new InvalidOperationException(
                    $"Install GitHub CLI and sign in with gh auth login. {error.Message}");
            }
        }

        async Task<GitReview> Inspect()
        {
            var local = ReadHead(path, token);
            var parent = item.Isolated ? ReadHead(root, token) : local;
            var targetClean = item.Isolated && project.Policy.AutoMerge ? Clean(root, token) : Task.FromResult(true);
            var state = Git(path, token, "--no-optional-locks", "status", "--short", "--untracked-files=all");
            var changes = ReadChanges(path, item.BaseRevision, token);
            await Task.WhenAll(local, parent, state, changes, targetClean);
            var (commit, branch) = await local;
            var (targetCommit, target) = await parent;
            var status = await state;
            var files = await changes;
            if (item.Isolated && branch != item.Branch)
                throw new InvalidOperationException("The task branch changed during inspection.");
            var diff = string.Join("\n", files.Select(f => f.Patch));
            return new GitReview(path, branch, target, commit, targetCommit, status + "\n" + diff)
            {
                Repository = repository,
                Files = files,
                TargetDirty = !await targetClean,
                CanCleanup = item.Isolated && target.Length != 0 && item.BaseRevision != commit &&
                    status.Length == 0 && await ContainsRevision(root, commit, token)
            };
        }
    }

    private static async Task<(string Revision, string Branch)> ReadHead(string path, CancellationToken token)
    {
        const string prefix = "refs/heads/";
        const int fields = 2;
        var result = await Git(path, token, "rev-parse", "HEAD", "--symbolic-full-name", "HEAD");
        var rows = result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (rows.Length != fields) throw new IOException("Unable to read the current Git revision.");
        return (rows[0], rows[1].StartsWith(prefix, StringComparison.Ordinal) ? rows[1][prefix.Length..] : "");
    }

    private static void RequireTarget(Project project, string target)
    {
        if (target.Length == 0) throw new InvalidOperationException("Check out a named branch first.");
        if (project.Policy.TargetBranch.Length > 0 && project.Policy.TargetBranch != target)
            throw new InvalidOperationException($"Switch to {project.Policy.TargetBranch} before continuing.");
    }

    private static async Task<string> MergedBranch(string root, WorkItem item, CancellationToken token)
    {
        var tip = (await Git(root, token, "rev-parse", "--verify", $"refs/heads/{item.Branch}")).Trim();
        if (item.BaseRevision == null || item.BaseRevision == tip || !await ContainsRevision(root, tip, token) ||
            (await Git(root, token, "merge-base", tip, item.BaseRevision)).Trim() != item.BaseRevision)
            throw new InvalidOperationException("Restore the original task worktree or merge its branch first.");
        return tip;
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
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) ||
            File.GetAttributes(Path.GetDirectoryName(path)!).HasFlag(FileAttributes.ReparsePoint) ||
            !File.Exists(Path.Combine(path, ".git")))
            throw new InvalidOperationException("The saved worktree is no longer a local checkout.");
        var main = Git(root, token, "rev-parse", "--path-format=absolute", "--git-common-dir");
        var linked = Git(path, token, "rev-parse", "--path-format=absolute", "--git-common-dir",
            "--show-toplevel", "--symbolic-full-name", "HEAD");
        await Task.WhenAll(main, linked);
        var rows = (await linked).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        const int fields = 3;
        const int reference = 2;
        if (rows.Length != fields || new RepositoryPath(rows[1]) != new RepositoryPath(path) ||
            rows[reference] != $"refs/heads/{item.Branch}" ||
            new RepositoryPath((await main).Trim()) != new RepositoryPath(rows[0]))
            throw new InvalidOperationException("The saved worktree or branch no longer matches this task.");
    }

    private static void RequireFileSelection(string root, IEnumerable<string> pending, string[] selected)
    {
        // Even a literal directory pathspec can stage its entire subtree or replace a tracked parent.
        var names = pending.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var chosen = selected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        const string conflict = "Review file and directory replacements in Git before committing.";
        foreach (var name in names)
        {
            if (chosen.Contains(name) && Directory.Exists(Path.Combine(root, name)))
                throw new InvalidOperationException(conflict);
            for (var slash = name.IndexOf('/'); slash >= 0; slash = name.IndexOf('/', slash + 1))
            {
                var parent = name[..slash];
                if (chosen.Contains(parent) || chosen.Contains(name) && names.Contains(parent))
                    throw new InvalidOperationException(conflict);
            }
        }
    }

    private static async Task CommitPathsAsync(GitReview review, string title, string[] paths, CancellationToken token)
    {
        var path = review.Directory;
        var metadata = (await Git(path, token, "rev-parse", "--absolute-git-dir")).TrimEnd();
        string[] operations = ["MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "rebase-apply", "rebase-merge"];
        if (operations.Any(name => Path.Exists(Path.Combine(metadata, name))))
            throw new InvalidOperationException("Finish the current Git operation before committing selected files.");
        var staged = await ReadIndex(token);
        var temporary = Directory.CreateTempSubdirectory("selkie-commit-");
        var index = Path.Combine(temporary.FullName, "index");
        try
        {
            var file = Path.Combine(temporary.FullName, "paths");
            var selection = $"--pathspec-from-file={file}";
            const string nul = "--pathspec-file-nul";
            const string literal = "--literal-pathspecs";
            // Start from HEAD so a staged removal still has a path to remove, even for the last tracked file.
            await File.WriteAllTextAsync(file, string.Join('\0', paths) + '\0', token);
            await IndexGit("read-tree", review.Commit);
            await IndexGit(literal, "add", "-A", selection, nul);
            var names = await IndexGit("diff", "--cached", "--name-only", "--no-renames", "-z", review.Commit, "--");
            if (!paths.ToHashSet(StringComparer.Ordinal).SetEquals(names.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                || await ReadHead(path, token) != (review.Commit, review.Branch) || staged != await ReadIndex(token))
                throw new InvalidOperationException("The selected changes moved. Refresh the review before committing.");
            await IndexGit("commit", "-m", title);
            // After publication only synchronize selected entries. Never discard concurrent staging.
            if (staged != await ReadIndex(CancellationToken.None))
                throw new IOException("Commit created, but the index changed. Check staged changes in Git.");
            // Refresh stat data before parallel inspection. A stale entry can produce a raw header with no patch.
            await Git(path, CancellationToken.None, literal, "reset", "--quiet", "--refresh", "HEAD", selection, nul);
        }
        finally { temporary.Delete(true); }

        Task<string> ReadIndex(CancellationToken cancellation) =>
            Git(path, cancellation, "diff-index", "--cached", "--raw", "-z", review.Commit, "--");

        async Task<string> IndexGit(params string[] args)
        {
            var result = await Run("git", path, token, args, indexFile: index);
            if (result.ExitCode != 0) throw new IOException($"Git {args[0]} failed. {result.Error}");
            return result.Output;
        }
    }

    private static async Task<string> Git(string directory, CancellationToken token, params string[] arguments)
    {
        var result = await RunGit(directory, token, arguments);
        if (result.ExitCode != 0 && !(result.ExitCode == 1 && arguments.Contains("--no-index")))
            throw new IOException($"Git {arguments[0]} failed. {result.Error}");
        return result.Output;
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunGit(string directory,
        CancellationToken token, params string[] arguments) => await Run("git", directory, token, arguments);

    private static async Task<(int ExitCode, string Output, string Error)> Run(string executable, string directory,
        CancellationToken token, string[] arguments, bool cleanGitEnvironment = false, DirectoryInfo? preview = null,
        string? indexFile = null)
    {
        token.ThrowIfCancellationRequested();
        using var process = StartProcess(executable, directory, arguments, cleanGitEnvironment, preview, indexFile);
        var output = ReadBounded(process.StandardOutput, token);
        var errors = process.StandardError.ReadToEndAsync(token);
        await WaitForCommandAsync(process, $"{executable} {arguments.FirstOrDefault()}", _timeout, token);
        return (process.ExitCode, await output, await errors);
    }

    internal static async Task WaitForCommandAsync(Process process, string command, TimeSpan limit,
        CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(limit);
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            token.ThrowIfCancellationRequested();
            throw new TimeoutException($"{command} timed out after {limit:g}. Check Git status before retrying.");
        }
    }

    private static Process StartProcess(string executable, string directory, string[] arguments,
        bool cleanGitEnvironment, DirectoryInfo? preview = null, string? indexFile = null)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
        };
        if (cleanGitEnvironment)
        {
            var inherited = start.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase));
            foreach (var key in inherited.ToArray()) start.Environment.Remove(key);
        }
        if (indexFile != null) start.Environment["GIT_INDEX_FILE"] = indexFile;
        if (preview != null)
        {
            start.Environment["GIT_INDEX_FILE"] = Path.Combine(preview.FullName, "index");
            start.Environment["GIT_OBJECT_DIRECTORY"] = Path.Combine(preview.FullName, "objects");
        }
        start.Environment["GH_PROMPT_DISABLED"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        var process = Process.Start(start) ?? throw new IOException($"Unable to start {executable}.");
        process.StandardInput.Close();
        return process;
    }

    private static async Task<string> ReadBounded(StreamReader reader, CancellationToken token)
    {
        var buffer = new char[BUFFER_SIZE];
        var text = new System.Text.StringBuilder();
        var exceeded = false;
        while (await reader.ReadAsync(buffer, token) is var length && length > 0)
        {
            if (text.Length + length > MAX_PATCH_SIZE) exceeded = true;
            if (!exceeded) text.Append(buffer, 0, length);
        }
        if (exceeded) throw new InvalidDataException(LARGE_DIFF);
        return text.ToString();
    }

    private readonly IPullRequestProvider _pulls;
    private const int BUFFER_SIZE = 8192;
    private const int MAX_FILES = 500;
    private const int MAX_PATCH_SIZE = 2_000_000;
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(2);
}
