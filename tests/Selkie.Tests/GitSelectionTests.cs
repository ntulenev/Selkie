using System.Diagnostics;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class GitSelectionTests : IDisposable
{
    [Theory]
    [InlineData("single")]
    [InlineData("stale")]
    [InlineData("multiple")]
    [InlineData("conflict")]
    public async Task RevertingAMergedTaskProtectsTheOriginalBranch(string scenario)
    {
        const string file = "original.cs";
        var (project, card, path) = await PrepareAsync(file);
        var root = project.Path.Value;
        File.WriteAllText(Path.Combine(path, file), "task");
        Git(path, "commit", "-am", "one");
        if (scenario == "multiple") Git(path, "commit", "--allow-empty", "-m", "two");
        var tip = Git(path, "rev-parse", "HEAD");
        Git(root, "merge", "--ff-only", card.Branch);
        if (scenario == "conflict")
        {
            File.WriteAllText(Path.Combine(root, file), "later change");
            Git(root, "commit", "-am", "later");
        }
        var head = Git(root, "rev-parse", "HEAD");
        var request = new RepositoryRequest
        {
            Operation = RepositoryOperation.RevertTask, Head = head, Branch = "main", Card = card.Accept(),
            From = scenario == "stale" ? card.BaseRevision! : tip
        };
        Task<string> Revert() => _git.RepositoryAsync(project, request, default);
        if (scenario is "multiple" or "stale")
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(Revert);
            Assert.Contains("single-commit", error.Message);
            Assert.Equal("main", Git(root, "branch", "--show-current"));
        }
        else if (scenario == "conflict")
        {
            var error = await Assert.ThrowsAsync<IOException>(Revert);
            var recovery = Git(root, "branch", "--show-current");
            Assert.StartsWith("selkie/revert-", recovery);
            Assert.Contains(recovery, error.Message);
            Assert.Contains("git revert --abort", error.Message);
            Assert.Equal(file, Git(root, "diff", "--name-only", "--diff-filter=U"));
            Git(root, "revert", "--abort");
            Assert.Equal("later change", File.ReadAllText(Path.Combine(root, file)));
        }
        else
        {
            var result = await Revert();
            var recovery = Git(root, "branch", "--show-current");
            Assert.StartsWith("selkie/revert-", recovery);
            Assert.Contains(recovery, result);
            Assert.Equal(head, Git(root, "rev-parse", "HEAD^"));
            Assert.Equal("original", File.ReadAllText(Path.Combine(root, file)));
            Assert.False(File.Exists(Path.Combine(root, "unrelated.txt")));
        }
        Assert.Equal(head, Git(root, "rev-parse", "main"));
        Assert.Equal(tip, Git(root, "rev-parse", card.Branch));
        Assert.Empty(Git(root, "status", "--porcelain"));
    }

    [Theory]
    [InlineData(true, "source")]
    [InlineData(true, "source/child.txt")]
    [InlineData(false, "source")]
    [InlineData(false, "source/child.txt")]
    public async Task RejectsFileDirectoryReplacementsWithoutChangingTheIndex(bool wasFile, string selected)
    {
        var (project, card, path) = await PrepareAsync(wasFile ? "source" : "source/child.txt");
        var parent = Path.Combine(path, "source");
        var child = Path.Combine(parent, "child.txt");
        if (wasFile)
        {
            File.Delete(parent);
            Directory.CreateDirectory(parent);
        }
        else
        {
            File.Delete(child);
            Directory.Delete(parent);
        }
        var replacement = wasFile ? child : parent;
        File.WriteAllText(replacement, "unchecked");
        var review = await _git.GitAsync(project, card, GitAction.Inspect, null, default);
        Assert.Contains(review.Files, f => f.Path == selected && f.Pending);
        var before = Git(path, "ls-files", "--stage");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _git.GitAsync(project, card, GitAction.CommitSelected, review with { SelectedPaths = [selected] }, default));
        Assert.Contains("directory", error.Message);
        Assert.Equal(before, Git(path, "ls-files", "--stage"));
        Assert.Equal(review.Commit, Git(path, "rev-parse", "HEAD"));
        Assert.Equal("unchecked", File.ReadAllText(replacement));
        Assert.Equal("unrelated.txt", Git(path, "diff", "--cached", "--name-only"));
    }

    [Theory]
    [InlineData(GitAction.CommitSelected, "delete")]
    [InlineData(GitAction.CommitSelected, "rename")]
    [InlineData(GitAction.CommitSelected, "unstaged")]
    [InlineData(GitAction.Commit, "delete")]
    [InlineData(GitAction.Commit, "rename")]
    public async Task CommitsTheRemovedPathWithExactlyTheRequestedAdditions(GitAction action, string operation)
    {
        const string original = "before.cs";
        const string renamed = "renamed [1].cs";
        const string extra = "new [2].cs";
        var (project, card, path) = await PrepareAsync(original);
        var selection = new List<string> { original };
        if (operation == "rename")
        {
            Git(path, "mv", original, renamed);
            selection.Add(renamed);
        }
        else if (operation == "delete") Git(path, "rm", original);
        else File.Delete(Path.Combine(path, original));
        if (operation != "delete" || action == GitAction.Commit)
        {
            File.WriteAllText(Path.Combine(path, extra), "new");
            selection.Add(extra);
        }
        var review = await _git.GitAsync(project, card, GitAction.Inspect, null, default);
        var committed = await _git.GitAsync(project, card, action, review with { SelectedPaths = selection }, default);
        if (action == GitAction.Commit) selection.Add("unrelated.txt");
        Assert.Equal(selection.Order(), committed.Files.Where(f => !f.Pending).Select(f => f.Path).Order());
        Assert.Equal(action == GitAction.Commit ? "" : "unrelated.txt", Git(path, "diff", "--cached", "--name-only"));
        Assert.False(File.Exists(Path.Combine(path, original)));
        Assert.Equal(review.Commit, Git(path, "rev-parse", "HEAD^"));
        if (operation == "rename") Assert.Equal("original", Git(path, "show", "HEAD:" + renamed));
        if (selection.Contains(extra)) Assert.Equal("new", Git(path, "show", "HEAD:" + extra));
    }

    [Fact]
    public async Task RejectedCommitLeavesTheOriginalStagingAndWorkingFilesAlone()
    {
        var (project, card, path) = await PrepareAsync("before.cs");
        var hooks = _folder.CreateSubdirectory("hooks").FullName;
        File.WriteAllText(Path.Combine(hooks, "pre-commit"), "#!/bin/sh\necho rejected >&2\nexit 1\n");
        Git(path, "config", "core.hooksPath", hooks.Replace('\\', '/'));
        Git(path, "rm", "before.cs");
        File.WriteAllText(Path.Combine(path, "after.cs"), "replacement");
        var before = Git(path, "ls-files", "--stage");
        var review = await _git.GitAsync(project, card, GitAction.Inspect, null, default);
        var error = await Assert.ThrowsAsync<IOException>(() => _git.GitAsync(project, card,
            GitAction.CommitSelected, review with { SelectedPaths = ["before.cs", "after.cs"] }, default));
        Assert.Contains("rejected", error.Message);
        Assert.Equal(review.Commit, Git(path, "rev-parse", "HEAD"));
        Assert.Equal(before, Git(path, "ls-files", "--stage"));
        Assert.Equal("replacement", File.ReadAllText(Path.Combine(path, "after.cs")));
    }

    private async Task<(Project Project, WorkItem Item, string Path)> PrepareAsync(string name)
    {
        var root = _folder.CreateSubdirectory("project").FullName;
        Git(root, "init", "-b", "main");
        Git(root, "config", "user.name", "Selkie Test");
        Git(root, "config", "user.email", "test@example.invalid");
        var file = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "original");
        Git(root, "add", ".");
        Git(root, "commit", "-m", "base");
        var project = new Project("Local", new RepositoryPath(root)) { UseWorktrees = true };
        var task = new WorkItem(project.Id, "One change").Start(isolated: true);
        var (path, revision) = await _git.PrepareAsync(project, task, default);
        File.WriteAllText(Path.Combine(path.Value, "unrelated.txt"), "staged");
        Git(path.Value, "add", "unrelated.txt");
        return (project, task.RecordBase(revision).Complete("done"), path.Value);
    }

    private static string Git(string root, params string[] args)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
        };
        foreach (var argument in args) info.ArgumentList.Add(argument);
        using var git = Process.Start(info)!;
        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        Assert.Equal(0, git.ExitCode);
        return output.Trim();
    }

    public void Dispose()
    {
        foreach (var file in _folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
        _folder.Delete(true);
    }

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("selkie-selection-");
    private readonly GitWorkspace _git = new();
}
