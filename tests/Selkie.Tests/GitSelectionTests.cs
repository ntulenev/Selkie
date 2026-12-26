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
