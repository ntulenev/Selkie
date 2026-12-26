using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;
using Selkie.Presentation.ViewModels;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class WorktreeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IndexEditsInvalidateReviewsAndProtectPartialStaging(bool matchesHead)
    {
        var folder = Directory.CreateTempSubdirectory("selkie-index-review-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            const string name = "Demo.cs";
            File.WriteAllText(Path.Combine(root, name), "original");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root)) { UseWorktrees = true };
            var task = new WorkItem(project.Id, "Review index").Start(isolated: true);
            var git = new GitWorkspace();
            var (path, revision) = await git.PrepareAsync(project, task, default);
            task = task.RecordBase(revision).Complete("done");
            var file = Path.Combine(path.Value, name);

            async Task<GitReview> StageAsync(string text)
            {
                File.WriteAllText(file, text);
                Git(path.Value, "add", name);
                File.WriteAllText(file, matchesHead ? "original" : "working");
                return await git.GitAsync(project, task, GitAction.Inspect, null, default);
            }

            var before = await StageAsync("first");
            var current = await StageAsync("second");
            Assert.False(current.Matches(before));
            var change = Assert.Single(current.Files);
            Assert.True(change.PartiallyStaged);
            Assert.Contains("+second", change.Patch);
            Assert.Contains(matchesHead ? "+original" : "+working", change.Patch);
            Assert.False(change.CanAutoCommit);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                git.GitAsync(project, task, GitAction.CommitSelected, before with { SelectedPaths = [name] }, default));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                git.GitAsync(project, task, GitAction.Commit, current, default));
            Assert.True(current.Matches(await git.GitAsync(project, task, GitAction.Inspect, null, default)));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task BatchPreviewKeepsStagedFilesAndLeavesNewFilesUntracked()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-batch-");
        try
        {
            var root = folder.FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            File.WriteAllText(Path.Combine(root, ".gitignore"), "*.ignored\n");
            Git(root, "add", ".gitignore");
            Git(root, "commit", "-m", "base");
            File.WriteAllText(Path.Combine(root, "staged.cs"), "staged");
            Git(root, "add", "staged.cs");
            var index = Path.Combine(root, ".git", "index");
            var before = File.ReadAllBytes(index);
            var source = folder.CreateSubdirectory("src").FullName;
            for (var i = 0; i < 497; i++)
                File.WriteAllText(Path.Combine(source, $"[new] {i}.cs"), $"// source {i}");
            File.WriteAllText(Path.Combine(source, "hidden.ignored"), "excluded");
            File.WriteAllText(Path.Combine(source, "пустой.cs"), "");
            File.WriteAllBytes(Path.Combine(source, "binary.dat"), [0, 1, 2]);
            var project = new Project("Local", new RepositoryPath(root));
            var item = new WorkItem(project.Id, "Preview").Start().Complete("done");
            var git = new GitWorkspace();
            var review = await git.GitAsync(project, item, GitAction.Inspect, null, default);
            Assert.Equal(500, review.Files.Count);
            Assert.Contains(review.Files, f => f.Path == "staged.cs");
            Assert.Contains(review.Files, f => f.Path == "src/пустой.cs" && f.NewSource);
            Assert.Contains(review.Files, f => f.Path == "src/binary.dat" && f.Patch.Contains("GIT binary patch"));
            Assert.Contains(review.Files, f => f.Path == "src/[new] 496.cs" && f.Patch.Contains("+// source 496"));
            Assert.DoesNotContain("hidden.ignored", review.Diff);
            Assert.Equal(before, File.ReadAllBytes(index));
            File.WriteAllText(Path.Combine(source, "extra.cs"), "// extra");
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                git.GitAsync(project, item, GitAction.Inspect, null, default));
            Assert.Equal(before, File.ReadAllBytes(index));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task CommitsLongLiteralSelectionsWithoutIncludingOtherStagedFiles()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-paths-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            var names = Enumerable.Range(1, 390).Select(i => $"[file] {new string('a', 90)} {i}.cs").ToArray();
            const string other = "unselected.cs";
            foreach (var name in names.Append(other)) File.WriteAllText(Path.Combine(root, name), "before");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root)) { UseWorktrees = true };
            var task = new WorkItem(project.Id, "One large selection").Start(isolated: true);
            var git = new GitWorkspace();
            var (path, revision) = await git.PrepareAsync(project, task, default);
            task = task.RecordBase(revision).Complete("done");
            foreach (var name in names.Append(other)) File.WriteAllText(Path.Combine(path.Value, name), "after");
            Git(path.Value, "add", other);
            var review = await git.GitAsync(project, task, GitAction.Inspect, null, default);
            var result = await git.GitAsync(project, task, GitAction.CommitSelected,
                review with { SelectedPaths = names }, default);
            Assert.NotEqual(revision, result.Commit);
            Assert.Equal(names.Length, result.Files.Count(f => !f.Pending));
            Assert.Equal(other, Assert.Single(result.Files, f => f.Pending).Path);
            Git(path.Value, "diff", "--quiet");
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CommandTimeoutIsDistinctFromUserCancellation(bool cancel)
    {
        using var stop = new CancellationTokenSource();
        using var process = Process.Start(new ProcessStartInfo("git", "hash-object --stdin")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
        })!;
        if (cancel) stop.Cancel();
        var wait = GitWorkspace.WaitForCommandAsync(process, "git push", TimeSpan.FromMilliseconds(100), stop.Token);
        if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        else
        {
            var error = await Assert.ThrowsAsync<TimeoutException>(() => wait);
            Assert.Contains("git push timed out", error.GetBaseException().Message);
        }
        Assert.True(process.HasExited);
    }

    [Fact]
    public async Task RejectsStaleReviewsAndInvalidPartialOperationsWithoutChangingEitherCheckout()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-review-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie");
            Git(root, "config", "user.email", "test@example.invalid");
            File.WriteAllText(Path.Combine(root, "code.cs"), "original");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root)) { UseWorktrees = true };
            var git = new GitWorkspace();
            var active = new WorkItem(project.Id, "Review me").Start(isolated: true);
            var (path, revision) = await git.PrepareAsync(project, active, default);
            var item = active.RecordBase(revision).Complete("Done");
            var file = Path.Combine(path.Value, "code.cs");
            File.WriteAllText(file, "changed");
            var current = await git.GitAsync(project, item, GitAction.Inspect, null, default);
            var selected = current with { SelectedPaths = ["code.cs"] };
            Task<GitReview> Apply(GitAction action, GitReview review) =>
                git.GitAsync(project, item, action, review, default);
            foreach (var stale in new[]
            {
                selected with { Directory = root }, selected with { Branch = "other" },
                selected with { Target = "next" }, selected with { Commit = "old" },
                selected with { TargetCommit = "old" }, selected with { Diff = "old" },
                selected with { Repository = "another" }, selected with { Files = [] }
            })
                Assert.False(current.Matches(stale));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Apply(GitAction.CommitSelected, selected with { Commit = "old" }));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(GitAction.RestoreSelected, current));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(GitAction.CommitSelected, current));
            var missing = current with { SelectedPaths = ["missing.cs"] };
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(GitAction.RestoreSelected, missing));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(GitAction.CommitSelected, missing));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(GitAction.CreatePull, current));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(GitAction.Cleanup, current));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                git.GitAsync(project, item.Accept(), GitAction.Commit, current, default));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                git.GitAsync(project, active, GitAction.Commit, current, default));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Apply((GitAction)(-1), current));
            Git(path.Value, "add", "code.cs");
            var staged = await git.GitAsync(project, item, GitAction.Inspect, null, default);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Apply(GitAction.RestoreSelected, staged with { SelectedPaths = ["code.cs"] }));
            Assert.Equal("changed", File.ReadAllText(file));
            Assert.Equal("original", File.ReadAllText(Path.Combine(root, "code.cs")));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task StreamsLargeChangesAndTruncatesOnlyTheSelectedPatch()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-wide-");
        try
        {
            var root = folder.FullName;
            Git(root, "init", "-b", "main");
            var info = new ProcessStartInfo("git", "fast-import --quiet")
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
            };
            const int paths = 12000;
            using (var import = Process.Start(info)!)
            {
                using (var input = import.StandardInput)
                {
                    input.AutoFlush = false;
                    input.NewLine = "\n";
                    input.WriteLine("commit refs/heads/main");
                    input.WriteLine("committer Test <test@example.invalid> 1700000000 +0000");
                    input.WriteLine("data 4\nWide");
                    input.WriteLine("M 100644 inline huge.txt\ndata 3000000");
                    input.WriteLine(new string('x', 3000000));
                    var prefix = new string('a', 170);
                    for (var index = 0; index < paths; index++)
                        input.WriteLine($"M 100644 inline lib/{index / 100:D3}/{prefix}{index:D5}.cs\ndata 4\ntest");
                    input.WriteLine();
                }
                await import.WaitForExitAsync();
                Assert.Equal(0, import.ExitCode);
            }

            var git = new GitWorkspace();
            var path = new RepositoryPath(root);
            var commit = Assert.Single((await git.TimelineAsync(path, true, 0, 1, default)).Commits);
            var first = await git.FilesAsync(path, commit, default);
            Assert.Equal(paths + 1, first.Total);
            Assert.Equal(100, first.Directories["lib/119"]);
            Assert.Equal(1, first.Directories[""]);
            var filtered = await git.FilesAsync(path, commit, default, filter: "11999.CS", directory: "lib/119");
            Assert.EndsWith("11999.cs", Assert.Single(filtered.Files).Path);
            Assert.Empty((await git.FilesAsync(path, commit, default, filter: "11999", directory: "")).Files);
            Assert.Equal(GitChangePage.SIZE, first.Files.Length);
            var preview = await git.PatchAsync(path, commit, first.Files[0], default);
            Assert.True(preview.Truncated);
            Assert.Contains("diff --git", preview.Text);
            Assert.True(preview.Text.Length < 10000);
            var last = Assert.Single((await git.FilesAsync(path, commit, default, paths)).Files);
            Assert.EndsWith("11999.cs", last.Path);
            Assert.False((await git.PatchAsync(path, commit, last, default)).Truncated);
            Assert.True((await git.StatusAsync(path, default)).More);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public void GraphPreservesBothSidesOfAMergeAndReusesTheLaneAfterJoining()
    {
        static GitCommit Commit(string id, params string[] parents) => new()
        {
            Id = id, Parents = parents, Subject = "Change " + id, Author = "Developer",
            Authored = DateTimeOffset.UtcNow, References = ""
        };
        var rows = CommitGraph.Layout([Commit("D", "B", "C"), Commit("C", "A"),
            Commit("B", "A"), Commit("A"), Commit("E")]);
        Assert.Equal([0, 1], rows[0].Outgoing);
        Assert.True(rows[1].Incoming);
        Assert.Equal([0], rows[1].Through);
        Assert.Equal([1], rows[2].Outgoing);
        Assert.Equal([1], rows[2].Through);
        Assert.Equal(1, rows[3].Lane);
        Assert.Empty(rows[3].Outgoing);
        Assert.False(rows[4].Incoming);
        Assert.Equal(0, rows[4].Lane);
        Assert.True(rows[1].Matches("change c"));
        var graph = new CommitGraph();
        var pages = graph.Append(rows.Take(2).Select(r => r.Commit))
            .Concat(graph.Append(rows.Skip(2).Select(r => r.Commit)));
        foreach (var (expected, actual) in rows.Zip(pages))
        {
            Assert.Equal(expected.Lane, actual.Lane);
            Assert.Equal(expected.Through, actual.Through);
            Assert.Equal(expected.Outgoing, actual.Outgoing);
            Assert.Equal(expected.Incoming, actual.Incoming);
        }
    }

    [Fact]
    public async Task GitTimelineReadsMergeParentsTagRenameAndUntrackedFilesInPages()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-graph-");
        try
        {
            var root = folder.FullName;
            var path = new RepositoryPath(root);
            var git = new GitWorkspace();
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            Assert.Empty((await git.TimelineAsync(path, true, 0, 10, default)).Commits);
            var nested = new RepositoryPath(folder.CreateSubdirectory("nested").FullName);
            await Assert.ThrowsAsync<InvalidOperationException>(() => git.TimelineAsync(nested, false, 0, 10, default));
            File.WriteAllText(Path.Combine(root, "before.txt"), "initial value");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "First");
            Git(root, "switch", "-c", "feature/demo");
            Git(root, "mv", "before.txt", "[demo] rates.txt");
            Git(root, "commit", "-m", "Rename");
            Git(root, "switch", "main");
            File.WriteAllText(Path.Combine(root, "other.txt"), "another");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "Other change");
            Git(root, "merge", "--no-ff", "feature/demo", "-m", "Merge feature");
            Git(root, "tag", "v1.0.0");
            File.WriteAllText(Path.Combine(root, "pending.txt"), "untracked");
            var first = await git.TimelineAsync(path, false, 0, 2, default);
            Assert.True(first.More);
            Assert.Equal(2, first.Commits.Length);
            var merge = first.Commits.First();
            Assert.Equal(2, merge.Parents.Length);
            Assert.Contains("v1.0.0", merge.References);
            var status = await git.StatusAsync(path, default);
            Assert.Contains("main", status.Checkout);
            Assert.Contains("pending.txt", Assert.Single(status.Pending));
            var rename = Assert.Single((await git.FilesAsync(path, merge, default)).Files);
            Assert.Equal("before.txt", rename.Previous);
            Assert.Equal(rename, Assert.Single((await git.FilesAsync(path, merge, default, filter: "before")).Files));
            Assert.Equal("[demo] rates.txt", rename.Path);
            var renamePatch = await git.PatchAsync(path, merge, rename, default);
            Assert.False(renamePatch.Truncated);
            Assert.Contains("rename to", renamePatch.Text);
            var second = await git.TimelineAsync(path, false, 2, 2, default);
            Assert.False(second.More);
            var initial = second.Commits.Last();
            Assert.Empty(initial.Parents);
            async Task<GitTimeline> FindAsync(CommitField field, string text, int limit = 10) =>
                await git.TimelineAsync(path, true, 0, limit, default, new CommitSearch(field, text));
            Assert.Equal(initial.Id, Assert.Single((await FindAsync(CommitField.Hash, initial.Id[..10])).Commits).Id);
            Assert.Equal(initial.Id, Assert.Single((await FindAsync(CommitField.Message, "FIRST")).Commits).Id);
            Assert.Empty((await FindAsync(CommitField.Message, "F.*t")).Commits);
            Assert.True((await FindAsync(CommitField.Author, "example.invalid", 2)).More);
            Assert.Contains((await FindAsync(CommitField.Date, DateTime.UtcNow.ToString("yyyy-MM-dd"))).Commits,
                c => c.Id == merge.Id);
            await Assert.ThrowsAsync<ArgumentException>(() => FindAsync(CommitField.Date, "bad"));
            await Assert.ThrowsAsync<ArgumentException>(() => FindAsync(CommitField.Hash, "--all"));
            var added = Assert.Single((await git.FilesAsync(path, initial, default)).Files);
            Assert.Contains("+initial value", (await git.PatchAsync(path, initial, added, default)).Text);
            await Assert.ThrowsAsync<ArgumentException>(() => git.PatchAsync(path, initial with { Id = "--all" }, added, default));
            var history = new ProjectHistory(git, new Project("Demo", path));
            await history.RefreshCommand.ExecuteAsync(null);
            Assert.Equal(4, history.Rows.Count);
            history.Query = "rename";
            Assert.Equal("Rename", history.Selected!.Commit.Subject);
            history.Query = "first";
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (!history.Patch.Contains("+initial value")) await Task.Delay(20, timeout.Token);
            Assert.Equal("before.txt", history.File!.Path);
            history.Close();
            Assert.True(File.Exists(Path.Combine(root, "pending.txt")));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData(GitAction.Commit)]
    [InlineData(GitAction.Merge)]
    [InlineData(GitAction.CheckMerge)]
    [InlineData(null)]
    public async Task OnlyLocalGitFailuresFallBackToReview(GitAction? failure)
    {
        var git = System.Reflection.DispatchProxy.Create<IGitWorkspace, CancelledCleanupGit>();
        ((CancelledCleanupGit)git).FailOn = failure;
        var project = new Project("Demo", new RepositoryPath(Path.GetTempPath()))
        {
            UseWorktrees = true, VerifyBuild = true, VerifyTests = true,
            Policy = new ExecutionPolicy
            {
                AutoCommit = true, AutoMerge = true, TargetBranch = "main", FastForwardOnly = true, RequireTests = true
            }
        };
        var review = new WorkItem(project.Id, "One").Start(isolated: true).RecordBase("aaaa").Complete("done");
        var delivery = new AutomaticDelivery(git, new DeliveryVerifier(project.Path.Value, true));
        var events = new List<string>();
        void Reserve()
        {
            if (failure == null) throw new InvalidOperationException("Git is busy.");
        }
        var result = delivery.DeliverAsync(project, review, [], Reserve, (_, text) => events.Add(text), default);
        if (failure == GitAction.Merge)
            await Assert.ThrowsAsync<IOException>(() => result);
        else
        {
            Assert.Equal(DeliveryOutcome.Review, await result);
            if (failure != GitAction.CheckMerge) Assert.Single(events);
            Assert.Contains(failure == null ? "Git is busy" : "Git failed", events.Last());
        }
    }

    [Fact]
    public async Task CancellationDuringCleanupPreservesVerifiedDelivery()
    {
        using var stop = new CancellationTokenSource();
        var git = System.Reflection.DispatchProxy.Create<IGitWorkspace, CancelledCleanupGit>();
        ((CancelledCleanupGit)git).Stop = stop;
        var project = new Project("Demo", new RepositoryPath(Path.GetTempPath()))
        {
            UseWorktrees = true, VerifyBuild = true, VerifyTests = true,
            Policy = new ExecutionPolicy
            {
                AutoCommit = true, AutoMerge = true, TargetBranch = "main", FastForwardOnly = true,
                RequireTests = true, CleanMerged = true
            }
        };
        project.ValidateScheduling();
        var review = new WorkItem(project.Id, "One").Start(isolated: true).RecordBase("aaaa").Complete("done");
        var delivery = new AutomaticDelivery(git, new DeliveryVerifier(project.Path.Value, true));
        var result = await delivery.DeliverAsync(project, review, [], () => { },
            (_, _) => stop.Token.ThrowIfCancellationRequested(), stop.Token);
        Assert.True(stop.IsCancellationRequested);
        Assert.True(result.Accepted);
        Assert.Equal("Cleanup cancelled", result.CleanupWarning);
        Assert.Null(result.VerificationError);
    }

    [Theory]
    [InlineData("staged")]
    [InlineData("unstaged")]
    [InlineData("untracked")]
    [InlineData("branch")]
    [InlineData("ignored")]
    public async Task OnlyCleanTargetsAreAcceptedAfterVerification(string change)
    {
        var folder = Directory.CreateTempSubdirectory("selkie-target-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            Git(root, "config", "status.showUntrackedFiles", "no");
            File.WriteAllText(Path.Combine(root, ".gitignore"), "*.ignored\n");
            var source = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "src")).FullName, "Demo.cs");
            File.WriteAllText(source, "original");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root))
            {
                UseWorktrees = true, VerifyBuild = true, VerifyTests = true,
                Policy = new ExecutionPolicy
                {
                    AutoCommit = true, AutoMerge = true, CleanMerged = true, TargetBranch = "main",
                    FastForwardOnly = true, RequireTests = true
                }
            };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "db") }));
            var agent = new FakeAgent
            {
                Run = (attempt, _) =>
                {
                    File.WriteAllText(Path.Combine(attempt.Project.Path.Value, "src", "Demo.cs"), "reviewed");
                    return Task.FromResult("Done");
                }
            };
            var verifier = new DeliveryVerifier(root, true)
            {
                OnTarget = () =>
                {
                    if (change == "branch") Git(root, "switch", "-c", "different");
                    else if (change is "untracked" or "ignored")
                        File.WriteAllText(Path.Combine(root, "new." + change), "output");
                    else
                    {
                        File.WriteAllText(source, "edited");
                        if (change == "staged") Git(root, "add", "src/Demo.cs");
                    }
                }
            };
            using var logs = new LoggerFactory();
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(), new GitRepositoryProbe(),
                new GitWorkspace(), verifier);
            board.Save(project);
            var first = new WorkItem(project.Id, "Edit source");
            var next = new WorkItem(project.Id, "Next").WithDependencies([first.Id]);
            if (change == "ignored") board.Save(first);
            else board.EnqueuePlan([first, next]);
            board.Schedule(true);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            while (board.Tasks(project.Id).Any(t => t.Stage == Stage.InProgress)) await Task.Delay(20, timeout.Token);
            var result = board.Tasks(project.Id).Single(t => t.Id == first.Id);
            var interrupted = change != "ignored";
            Assert.True(result.Stage == (interrupted ? Stage.Review : Stage.Done),
                string.Join(" / ", board.History(first.Id).Select(e => e.Text)));
            Assert.Equal(interrupted, board.Projects().Single().QueuePaused);
            Assert.Equal(interrupted, Directory.Exists(GitWorkspace.Location(project, result)));
            if (interrupted)
            {
                Assert.Equal(Stage.Todo, board.Tasks(project.Id).Single(t => t.Id == next.Id).Stage);
                Assert.Contains(board.History(first.Id), e => e.Text.Contains("checkout changed"));
            }
            Assert.Equal(change is "staged" or "unstaged" ? "edited" : "reviewed", File.ReadAllText(source));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData(true, "normal")]
    [InlineData(false, "normal")]
    [InlineData(true, "pause")]
    [InlineData(true, "no-refresh")]
    [InlineData(true, "rename")]
    [InlineData(true, "disable")]
    [InlineData(true, "dirty")]
    [InlineData(true, "large")]
    public async Task AutomatedDeliveryRechecksTargetAndPausesOnFailure(bool success, string scenario)
    {
        var folder = Directory.CreateTempSubdirectory("selkie-automated-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            if (scenario == "no-refresh") Git(root, "config", "diff.autoRefreshIndex", "false");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            Git(root, "commit", "--allow-empty", "-m", "base");
            var policy = new ExecutionPolicy
            {
                AutoCommit = true, TargetBranch = "main", FastForwardOnly = true, RequireTests = true,
                AutoMerge = true, AllowNewSource = true, CleanMerged = true
            };
            var project = new Project("Local", new RepositoryPath(root))
                { UseWorktrees = true, VerifyBuild = true, VerifyTests = true, Policy = policy };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "db") }));
            using var logs = new LoggerFactory();
            Board? running = null;
            var agent = new FakeAgent
            {
                Run = (attempt, _) =>
                {
                    var path = Directory.CreateDirectory(Path.Combine(attempt.Project.Path.Value, "src"));
                    if (scenario == "pause") running!.SetQueuePaused(project.Id, true);
                    if (scenario == "rename") running!.Save(project with { Name = "Renamed" }, project);
                    if (scenario == "disable")
                        running!.Save(project with { Policy = policy with { AutoCommit = false, AutoMerge = false } }, project);
                    if (scenario == "dirty") File.WriteAllText(Path.Combine(root, "unrelated.txt"), "pending");
                    if (scenario == "large")
                        for (var index = 0; index < 500; index++)
                            File.WriteAllText(Path.Combine(path.FullName, $"{index}.cs"), "// source");
                    var source = Path.Combine(path.FullName, "Demo.cs");
                    if (attempt.Item.Title == "Extend demo")
                    {
                        Assert.Equal("// original", File.ReadAllText(source));
                        File.AppendAllText(source, " and verified");
                    }
                    else File.WriteAllText(source, "// original");
                    return Task.FromResult("Done");
                }
            };
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(), new GitRepositoryProbe(),
                new GitWorkspace(), new DeliveryVerifier(root, success));
            running = board;
            board.Save(project);
            var task = new WorkItem(project.Id, "Add demo").Plan("Release / Demo / Setup / File");
            var next = new WorkItem(project.Id, "Extend demo").WithDependencies([task.Id]);
            if (scenario is "rename" or "no-refresh") board.Save(task);
            else board.EnqueuePlan([task, next]);
            board.Schedule(true);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            while (board.Tasks(project.Id).Any(t => t.Stage == Stage.InProgress)) await Task.Delay(20, timeout.Token);
            var result = board.Tasks(project.Id).Single(t => t.Id == task.Id);
            string DeliveryLog() => string.Join(" / ", board.History(task.Id).Select(e => e.Text));
            if (scenario is "rename" or "no-refresh")
            {
                Assert.True(result.Stage == Stage.Done, DeliveryLog());
                Assert.Equal(scenario == "rename" ? "Renamed" : "Local", board.Projects().Single().Name);
                return;
            }
            var nextStage = board.Tasks(project.Id).Single(t => t.Id == next.Id).Stage;
            if (scenario != "normal")
            {
                Assert.Equal(Stage.Todo, nextStage);
                Assert.Equal("Done", result.Result);
                if (scenario == "pause")
                {
                    Assert.True(result.Stage == Stage.Done, DeliveryLog());
                    Assert.True(board.Projects().Single().QueuePaused);
                }
                else
                {
                    Assert.Equal(Stage.Review, result.Stage);
                    var reason = scenario switch
                    {
                        "disable" => "settings changed",
                        "dirty" => "clean branch",
                        _ => "large diff"
                    };
                    var events = board.History(task.Id);
                    Assert.Contains(events, e => e.Source == "Delivery" && e.Text.Contains(reason));
                    Assert.Equal(scenario == "dirty", events.Any(e => e.Text.Contains("Created local commit")));
                    Assert.False(File.Exists(Path.Combine(root, "src", "Demo.cs")));
                }
                return;
            }
            Assert.True(nextStage == (success ? Stage.Done : Stage.Todo),
                DeliveryLog() + " / " + string.Join(" / ", board.History(next.Id).Select(e => e.Text)));
            if (success)
            {
                Assert.Equal("// original and verified", File.ReadAllText(Path.Combine(root, "src", "Demo.cs")));
                board.Schedule(false);
                var preview = await board.ReleaseAsync(project.Id, ReleaseBump.Major, null, timeout.Token);
                Assert.Contains("Extend demo", preview.Notes);
            }
            Assert.True(result.Stage == (success ? Stage.Done : Stage.Review), DeliveryLog());
            Assert.True(File.Exists(Path.Combine(root, "src", "Demo.cs")));
            Assert.Equal(!success, board.Projects().Single().QueuePaused);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData("{bad json}")]
    [InlineData("""{"Unknown":"Which tests?"}""")]
    public async Task RetryRequestsNewAssignmentsAfterInvalidCoordinatorOutput(string invalid)
    {
        var folder = Directory.CreateTempSubdirectory("selkie-coordinator-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            Git(root, "commit", "--allow-empty", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root))
            {
                UseWorktrees = true, Policy = new ExecutionPolicy { DelegateReviews = true }
            };
            var task = new WorkItem(project.Id, "Demo").WithWorkflow(new Workflow
            {
                Name = "Team", Turns = 5,
                Developer = new AgentProfile { Name = "Dev", Instructions = "Code", Access = ProfileAccess.Workspace }
            });
            var assignments = 0;
            var agent = new FakeAgent
            {
                Run = (attempt, _) =>
                {
                    if (attempt.Profile?.Name == "Coordinator" && attempt.StagePrompt.Contains("Allowed roles"))
                        return Task.FromResult(++assignments == 1 ? invalid : """{"Testing":"Which tests?"}""");
                    return Task.FromResult("Done");
                }
            };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "db") }));
            using var logs = new LoggerFactory();
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(), new GitRepositoryProbe(),
                new GitWorkspace(), new StackVerifier());
            board.Save(project);
            board.Save(task);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            foreach (var expected in new[] { Stage.Blocked, Stage.Review })
            {
                board.Start(task.Id);
                while (board.Snapshot().Single().Stage == Stage.InProgress) await Task.Delay(20, timeout.Token);
                var result = board.Snapshot().Single();
                Assert.True(result.Stage == expected, result.Reason);
                if (expected == Stage.Blocked) Assert.Empty(store.Checkpoints(task.Id, result.Attempt));
            }
            Assert.Equal(2, assignments);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Theory]
    [InlineData("unchanged", 1)]
    [InlineData("plan", 1)]
    [InlineData("plan edited", 2)]
    [InlineData("symbols", 1)]
    [InlineData("guidance", 2)]
    [InlineData("edited", 2)]
    [InlineData("fresh", 2)]
    [InlineData("attachment", 2)]
    [InlineData("follow-up attachment", 3)]
    public async Task ResumesOnlyMatchingCheckoutsAfterReopening(string scenario, int implementations)
    {
        var folder = Directory.CreateTempSubdirectory("selkie-recovery-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            File.WriteAllText(Path.Combine(root, "Demo.cs"), "namespace Test; public class Demo { }");
            Git(root, "add", "Demo.cs");
            Git(root, "commit", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root))
            {
                UseWorktrees = true, Policy = new ExecutionPolicy { IncludeSymbols = scenario is "symbols" or "guidance" }
            };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "db") }));
            using var logs = new LoggerFactory();
            var developer = new AgentProfile { Name = "Dev", Instructions = "Code", Access = ProfileAccess.Workspace };
            var task = new WorkItem(project.Id, "Demo").WithWorkflow(new Workflow
            {
                Name = "Review", Developer = developer,
                Reviewer = developer with { Name = "Review", Access = ProfileAccess.ReadOnly }
            });
            var followUp = scenario == "follow-up attachment";
            var disconnectOn = followUp ? 2 : 1;
            var image = TaskAttachment.Create(Path.Combine(folder.FullName, "screenshot.png"), [1, 2, 3]);
            if (scenario == "attachment") task = task.WithAttachments([image]);
            var file = "";
            var writes = 0;
            var reviews = 0;
            var agent = new FakeAgent
            {
                Run = (attempt, _) =>
                {
                    if (attempt.RequireVerdict)
                    {
                        if (++reviews == disconnectOn) throw new IOException("stream disconnected");
                        return Task.FromResult("""{"passed":true,"summary":"Good"}""");
                    }
                    writes++;
                    attempt.Thread("worktree-thread");
                    file = Path.Combine(attempt.Project.Path.Value, "Demo.cs");
                    File.WriteAllText(file, "namespace Test; public class Demo { public void Run() {} }");
                    return Task.FromResult("Done");
                }
            };
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            for (var pass = 0; pass < 2; pass++)
            {
                await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(), new GitRepositoryProbe(),
                    new GitWorkspace(), new StackVerifier());
                if (pass == 0) { board.Save(project); board.Save(task); }
                else if (scenario == "guidance") board.Save(project with { Instructions = "Use async methods" });
                else if (scenario is "edited" or "plan edited") File.WriteAllText(file, "// changed");
                if (scenario is "plan" or "plan edited")
                    board.RunPlan(project.Id, pass == 0 ? new PlanRun { Cards = [task.Id] }
                        : board.Projects().Single().Policy.LastPlan!);
                else board.Start(task.Id, fresh: pass == 1 && scenario == "fresh");
                if (pass == 0 && followUp)
                {
                    while (board.Snapshot().Single().Stage == Stage.InProgress) await Task.Delay(20, timeout.Token);
                    var ready = board.Snapshot().Single();
                    Assert.Equal(Stage.Review, ready.Stage);
                    board.RequestChanges(ready, "Match this screenshot", [image]);
                }
                while (board.Tasks(project.Id).Single().Stage == Stage.InProgress) await Task.Delay(20, timeout.Token);
                var result = board.Tasks(project.Id).Single();
                Assert.True(result.Stage == (pass == 0 ? Stage.Blocked : Stage.Review), result.Reason);
                if (pass == 0 && (followUp || scenario == "attachment"))
                    Assert.Empty(store.Checkpoints(task.Id, result.Attempt));
            }
            Assert.Equal(implementations, writes);
            Assert.Equal(disconnectOn + 1, reviews);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task VerifiedIsolatedTaskCanCommitMergeAndTagOnlyTheConfirmedLocalRevision()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-delivery-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            File.WriteAllText(Path.Combine(root, "Demo.cs"), "// original");
            File.WriteAllText(Path.Combine(root, "Demo.csproj"), """
                <Project>
                  <Target Name="Restore" />
                  <Target Name="Build" />
                  <Target Name="VSTest" />
                </Project>
                """);
            Git(root, "add", ".");
            Git(root, "commit", "-m", "base");
            Git(root, "tag", "v1.9.9");
            var policy = new ExecutionPolicy { AutoCommit = true, TargetBranch = "main", FastForwardOnly = true };
            var project = new Project("Local", new RepositoryPath(root))
                { UseWorktrees = true, VerifyBuild = true, VerifyTests = true, Policy = policy };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "db") }));
            using var logs = new LoggerFactory();
            var agent = new FakeAgent
            {
                Run = (attempt, _) =>
                {
                    File.WriteAllText(Path.Combine(attempt.Project.Path.Value, "Demo.cs"), "// revised");
                    return Task.FromResult("Ready");
                }
            };
            var git = new GitWorkspace();
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(), new GitRepositoryProbe(),
                git, new StackVerifier());
            board.Save(project);
            var task = new WorkItem(project.Id, "Update demo");
            board.Save(task);
            board.Start(task.Id);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var token = timeout.Token;
            while (board.Tasks(project.Id).Single().Stage == Stage.InProgress) await Task.Delay(20, token);
            var review = board.Tasks(project.Id).Single();
            Assert.True(review.Stage == Stage.Review, review.Reason);
            Assert.Contains(board.History(task.Id), entry => entry.Source == "Delivery" &&
                entry.Text.StartsWith("Created local commit"));
            var snapshot = await board.GitAsync(review, GitAction.Inspect, null, token);
            Assert.NotEqual(snapshot.Commit, snapshot.TargetCommit);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                board.ReleaseAsync(project.Id, ReleaseBump.Major, null, token));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                git.GitAsync(project with { Policy = policy with { TargetBranch = "other" } },
                    review, GitAction.Merge, snapshot, token));
            var follow = new WorkItem(project.Id, "Read merged source").WithDependencies([task.Id]);
            board.Save(follow);
            agent.Run = (attempt, _) => Task.FromResult(
                File.ReadAllText(Path.Combine(attempt.Project.Path.Value, "Demo.cs")));
            board.Schedule(true);
            Assert.Equal(Stage.Todo, board.Tasks(project.Id).Single(t => t.Id == follow.Id).Stage);
            await board.GitAsync(review, GitAction.MergeAndAccept, snapshot, token);
            Assert.Equal(Stage.Done, board.Tasks(project.Id).Single(t => t.Id == task.Id).Stage);
            board.Schedule(false);
            WorkItem Next() => board.Tasks(project.Id).Single(t => t.Id == follow.Id);
            while (Next().Stage == Stage.InProgress) await Task.Delay(20, token);
            Assert.True(Next().Stage == Stage.Review, Next().Reason);
            Assert.Equal("// revised", Next().Result);
            board.Accept(follow.Id);
            var preview = await board.ReleaseAsync(project.Id, ReleaseBump.Major, null, token);
            Assert.Equal("v2.0.0", preview.Tag);
            Assert.Contains("Update demo", preview.Notes);
            Git(root, "commit", "--allow-empty", "-m", "new revision");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                board.ReleaseAsync(project.Id, ReleaseBump.Major, preview, token));
            preview = await board.ReleaseAsync(project.Id, ReleaseBump.Major, null, token);
            await board.ReleaseAsync(project.Id, ReleaseBump.Major, preview, token);
            Git(root, "rev-parse", "--verify", "v2.0.0^{tag}");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                board.ReleaseAsync(project.Id, ReleaseBump.Major, preview, token));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public void ExcludesUntrackedAndBinaryFilesAndIgnoresUnstableTags()
    {
        Assert.False(new GitFile("Added.cs", "A", "text", true).CanAutoCommit);
        Assert.False(new GitFile("Data.cs", "M", "GIT binary patch", true).CanAutoCommit);
        Assert.False(new GitFile(".env", "M", "key", true).CanAutoCommit);
        Assert.Equal(("v1.10.0", "v1.10.1"), ReleasePlan.Next(
            ["v2.0.0-rc.3", "v1.10.0", "v1.9.0", "v02.0.0"], ReleaseBump.Patch));
        Assert.Equal(("", "v0.1.0"), ReleasePlan.Next([], ReleaseBump.Minor));
    }

    [Fact]
    public async Task ProjectContextRanksTrackedSourcesWithoutReadingFileContents()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-index-");
        try
        {
            var root = folder.FullName;
            Git(root, "init", "-b", "main");
            foreach (var name in new[] { "Setup.cs", "InvoiceService.cs", ".env", "secret.json" })
                File.WriteAllText(Path.Combine(root, name), "private body");
            string[] manifests = ["pom.xml", "build.gradle", "build.gradle.kts", "Cargo.toml", "pyproject.toml",
                "go.mod", "package.json", "requirements.txt"];
            foreach (var manifest in manifests) File.WriteAllText(Path.Combine(root, manifest), "private body");
            Git(root, ["add", "--", "Setup.cs", "InvoiceService.cs", ".env", "secret.json", .. manifests]);
            var project = new Project("Lab", new RepositoryPath(root));
            var store = new SqliteStore(Options.Create(new StorageOptions { FilePath = Path.Combine(root, "db") }));
            using var logs = new LoggerFactory();
            var prompt = "";
            var agent = new FakeAgent
            {
                Run = (attempt, _) =>
                {
                    prompt = attempt.Item.Title;
                    return Task.FromResult("""[{"title":"Test"}]""");
                }
            };
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(), new GitRepositoryProbe(),
                new GitWorkspace(), new StackVerifier());
            board.Save(project);
            Assert.Empty(await board.PreviewContextAsync(project.Id, "Invoice", default));
            board.Save(project with { Policy = new ExecutionPolicy { IncludeMap = true, Memory = "Use UTC" } });
            var preview = await board.PreviewContextAsync(project.Id, "Invoice", default);
            Assert.Contains("Use UTC", preview);
            Assert.Contains("Setup.cs", preview);
            Assert.All(manifests, manifest => Assert.Contains(manifest, preview));
            Assert.True(preview.IndexOf("InvoiceService.cs") < preview.IndexOf("Setup.cs"));
            Assert.DoesNotContain("private body", preview);
            Assert.DoesNotContain("secret.json", preview);
            Assert.DoesNotContain(".env", preview);
            await board.PlanAsync(project.Id, "Invoice", default);
            Assert.Contains(preview, prompt);
            File.WriteAllText(Path.Combine(root, "Setup.cs"), """
                namespace Company;
                class InvoiceProcessor(IFeed feed) { void Refresh() { var key = "do not send"; } }
                """);
            board.Save(project with { Policy = new ExecutionPolicy { IncludeSymbols = true } });
            var symbols = await board.PreviewContextAsync(project.Id, "Invoice", default);
            Assert.Contains("InvoiceProcessor", symbols);
            Assert.Contains("IFeed", symbols);
            Assert.Contains("Refresh", symbols);
            var file = Path.Combine(root, "Setup.cs");
            var time = File.GetLastWriteTimeUtc(file);
            File.WriteAllText(file, File.ReadAllText(file).Replace("Refresh", "Replace"));
            File.SetLastWriteTimeUtc(file, time);
            using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var partial = await board.PreviewContextAsync(project.Id, "Invoice", default);
                Assert.DoesNotContain("InvoiceProcessor", partial);
                Assert.Contains("Indexed 1 files", partial);
            }
            var revised = await board.PreviewContextAsync(project.Id, "Invoice", default);
            Assert.Contains("Replace", revised);
            Assert.DoesNotContain("Refresh", revised);
            Assert.DoesNotContain("do not send", symbols);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task RunsTwoDistinctBranchesAndReusesTheCheckoutOnFollowUp()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-git-");
        try
        {
            var root = folder.CreateSubdirectory("with spaces").FullName;
            Git(root, "init", "-b", "main");
            var remote = folder.CreateSubdirectory("origin.git").FullName;
            Git(remote, "init", "--bare");
            Git(root, "remote", "add", "origin", remote);
            Git(root, "config", "user.name", "Selkie Test");
            Git(root, "config", "user.email", "test@example.invalid");
            File.WriteAllText(Path.Combine(root, "base.txt"), "base");
            File.WriteAllText(Path.Combine(root, "demo.cs"), "original");
            Git(root, "add", "base.txt", "demo.cs");
            Git(root, "commit", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root)) { UseWorktrees = true, MaxConcurrency = 2 };
            var store = new SqliteStore(Options.Create(new StorageOptions
                { FilePath = Path.Combine(folder.FullName, "db") }));
            var git = new GitWorkspace();
            using var logs = new LoggerFactory();
            var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var active = 0;
            var agent = new FakeAgent
            {
                Run = async (attempt, token) =>
                {
                    var path = attempt.Project.Path.Value;
                    Assert.NotEqual(root, path);
                    attempt.Thread(attempt.Item.Title);
                    if (Interlocked.Increment(ref active) == 2) both.TrySetResult();
                    await both.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
                    File.WriteAllText(Path.Combine(path, "base.txt"), attempt.Item.Title);
                    return path;
                }
            };
            await using var board = TestBoard.Create(store, agent, logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), git, new StackVerifier());
            board.Save(project);
            board.Save(new WorkItem(project.Id, "One"));
            board.Save(new WorkItem(project.Id, "Two"));
            board.Schedule(true);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            while (board.Tasks(project.Id).Any(t => t.Stage == Stage.InProgress)) await Task.Delay(20, timeout.Token);
            var items = board.Tasks(project.Id);
            Assert.All(items, t => Assert.True(t.Stage == Stage.Review, t.Reason));
            Assert.NotEqual(items[0].Result, items[1].Result);
            Assert.Equal("base", File.ReadAllText(Path.Combine(root, "base.txt")));
            var task = items[0];
            board.RequestChanges(task, "Continue");
            while (board.Tasks(project.Id).Any(t => t.Stage == Stage.InProgress)) await Task.Delay(20, timeout.Token);
            var next = board.Tasks(project.Id).Single(t => t.Id == task.Id);
            Assert.Equal(task.Result, next.Result);
            Assert.Equal(task.BaseRevision, next.BaseRevision);
            var source = Path.Combine(next.Result!, "demo.cs");
            File.WriteAllText(source, "draft");
            var snapshot = await board.GitAsync(next, GitAction.Inspect, null, timeout.Token);
            var selection = snapshot with { SelectedPaths = ["demo.cs"] };
            File.WriteAllText(source, "later edit");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                board.GitAsync(next, GitAction.RestoreSelected, selection, timeout.Token));
            Assert.Equal("later edit", File.ReadAllText(source));
            snapshot = await board.GitAsync(next, GitAction.Inspect, null, timeout.Token);
            await board.GitAsync(next, GitAction.RestoreSelected,
                snapshot with { SelectedPaths = ["demo.cs"] }, timeout.Token);
            Assert.Equal("original", File.ReadAllText(source));
            File.WriteAllText(Path.Combine(next.Result!, "added.txt"), "added");
            var diff = await board.GitAsync(next, GitAction.Inspect, null, timeout.Token);
            Assert.Contains("+added", diff.Diff);
            Assert.Contains("-base", diff.Diff);
            Assert.Equal(2, diff.Files.Count(f => f.Pending));
            await Assert.ThrowsAsync<InvalidOperationException>(() => board.GitAsync(next, GitAction.CommitSelected,
                diff with { SelectedPaths = ["../outside"] }, timeout.Token));
            Git(next.Result!, "add", "base.txt");
            var staged = await board.GitAsync(next, GitAction.Inspect, null, timeout.Token);
            var partial = await board.GitAsync(next, GitAction.CommitSelected,
                staged with { SelectedPaths = ["added.txt"] }, timeout.Token);
            Assert.Equal("added.txt", Assert.Single(partial.Files, f => !f.Pending).Path);
            Assert.Equal("base.txt", Assert.Single(partial.Files, f => f.Pending).Path);
            var committed = await board.GitAsync(next, GitAction.Commit, partial, timeout.Token);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                board.GitAsync(next, GitAction.Merge, diff, timeout.Token));
            var dirty = Path.Combine(root, "pending.txt");
            File.WriteAllText(dirty, "unrelated");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                board.GitAsync(next, GitAction.Merge, committed, timeout.Token));
            Assert.Equal("unrelated", File.ReadAllText(dirty));
            File.Delete(dirty);
            var dependent = new WorkItem(project.Id, "After one").WithDependencies([next.Id]);
            board.Schedule(false);
            board.Save(dependent);
            board.Accept(next.Id);
            board.Start(dependent.Id);
            while (board.Tasks(project.Id).Any(t => t.Stage == Stage.InProgress)) await Task.Delay(20, timeout.Token);
            var held = board.Tasks(project.Id).Single(t => t.Id == dependent.Id);
            Assert.Equal(Block.Technical, held.Block);
            Assert.Contains("Merge prerequisite", held.Reason);
            Assert.False(Directory.Exists(GitWorkspace.Location(project, held)));
            board.Reopen(next.Id);
            next = board.Tasks(project.Id).Single(t => t.Id == next.Id);
            await board.GitAsync(next, GitAction.Push, committed, timeout.Token);
            Git(remote, "rev-parse", "--verify", next.Branch);
            var merged = await board.GitAsync(next, GitAction.Merge, committed, timeout.Token);
            Assert.True(merged.CanCleanup);
            var ignore = Path.Combine(root, ".git", "info", "exclude");
            File.AppendAllText(ignore, "\nlocal.tmp\n");
            var ignored = Path.Combine(next.Result!, "local.tmp");
            File.WriteAllText(ignored, "keep");
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                board.GitAsync(next, GitAction.Cleanup, merged, timeout.Token));
            Assert.True(File.Exists(ignored));
            File.Delete(ignored);
            var removed = await board.GitAsync(next, GitAction.Cleanup, merged, timeout.Token);
            Assert.True(removed.Removed);
            Assert.False(Directory.Exists(next.Result));
            Git(root, "rev-parse", "--verify", next.Branch);
            Assert.Equal(next.Title, File.ReadAllText(Path.Combine(root, "base.txt")));
            Assert.Equal("added", File.ReadAllText(Path.Combine(root, "added.txt")));
            board.Accept(next.Id);
            board.Start(dependent.Id);
            while (board.Tasks(project.Id).Any(t => t.Stage == Stage.InProgress)) await Task.Delay(20, timeout.Token);
            var resumed = board.Tasks(project.Id).Single(t => t.Id == dependent.Id);
            Assert.Equal(Stage.Review, resumed.Stage);
            Assert.Equal("added", File.ReadAllText(Path.Combine(resumed.Result!, "added.txt")));
            board.Reopen(next.Id);
            var reopened = board.Tasks(project.Id).Single(t => t.Id == next.Id);
            board.RequestChanges(reopened, "Another pass");
            while (board.Tasks(project.Id).Any(t => t.Stage == Stage.InProgress)) await Task.Delay(20, timeout.Token);
            Assert.True(Directory.Exists(next.Result));
            Assert.Equal(Stage.Review, board.Tasks(project.Id).Single(t => t.Id == next.Id).Stage);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task PreflightNamesConflictsWithoutTouchingTheProject()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-merge-");
        try
        {
            var root = folder.CreateSubdirectory("project").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.name", "Selkie");
            Git(root, "config", "user.email", "test@example.invalid");
            var file = Path.Combine(root, "name with spaces.txt");
            File.WriteAllText(file, "base");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "base");
            var project = new Project("Local", new RepositoryPath(root)) { UseWorktrees = true };
            var task = new WorkItem(project.Id, "conflict").Start(isolated: true);
            var git = new GitWorkspace();
            var token = CancellationToken.None;
            var (path, revision) = await git.PrepareAsync(project, task, token);
            task = task.RecordBase(revision).Complete("done");
            File.WriteAllText(file, "main changes");
            Git(root, "commit", "-am", "main");
            File.WriteAllText(Path.Combine(path.Value, Path.GetFileName(file)), "task changes");
            Git(path.Value, "commit", "-am", "task");
            var snapshot = await git.GitAsync(project, task, GitAction.Inspect, null, token);
            var check = await git.GitAsync(project, task, GitAction.CheckMerge, snapshot, token);
            Assert.Contains("name with spaces.txt", check.Conflicts);
            var merge = await git.GitAsync(project, task, GitAction.Merge, check, token);
            Assert.Contains("name with spaces.txt", merge.Conflicts);
            Assert.Equal("main changes", File.ReadAllText(file));
            Assert.False(File.Exists(Path.Combine(root, ".git", "MERGE_HEAD")));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task IntegrationTestsBothTipsWithoutMovingTheUsersCheckout()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-integration-");
        try
        {
            var root = folder.CreateSubdirectory("repo").FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.email", "test@example.invalid");
            Git(root, "config", "user.name", "Test");
            Git(root, "commit", "--allow-empty", "-m", "root");
            var workspace = new GitWorkspace();
            var project = new Project("Demo", new RepositoryPath(root));
            var head = (await workspace.RepositoryAsync(project, new(), default)).Split(' ')[0];
            var tips = new List<string>();
            foreach (var name in new[] { "one", "two" })
            {
                Git(root, "switch", "-c", name, "main");
                File.WriteAllText(Path.Combine(root, name), name);
                Git(root, "add", name);
                Git(root, "commit", "-m", name);
                tips.Add((await workspace.RepositoryAsync(project, new(), default)).Split(' ')[0]);
            }
            Git(root, "switch", "main");
            var combined = await workspace.RepositoryAsync(project, new RepositoryRequest
            {
                Operation = RepositoryOperation.Integrate, Head = head, Branch = "main", From = tips[0], To = tips[1]
            }, default);
            Assert.True(File.Exists(Path.Combine(combined, "one")));
            Assert.True(File.Exists(Path.Combine(combined, "two")));
            Assert.False(File.Exists(Path.Combine(root, "one")));
            Assert.StartsWith(head + " main", await workspace.RepositoryAsync(project, new(), default));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task CheckpointRestoresOnSeparateBranchOnlyFromReviewedCleanTip()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-checkpoints-");
        try
        {
            var root = folder.FullName;
            Git(root, "init", "-b", "main");
            Git(root, "config", "user.email", "test@example.invalid");
            Git(root, "config", "user.name", "Test");
            var file = Path.Combine(root, "sample.txt");
            File.WriteAllText(file, "first");
            Git(root, "add", ".");
            Git(root, "commit", "-m", "first");
            var git = new GitWorkspace();
            var project = new Project("Example", new RepositoryPath(root));
            var card = new WorkItem(project.Id, "Sample").Start();
            var first = (await git.CheckpointAsync(project, card, default)).Split(' ')[0];
            File.WriteAllText(file, "second");
            Git(root, "commit", "-am", "second");
            var points = await git.RepositoryAsync(project, new(), default);
            Assert.Contains(card.Id.Value.ToString("N"), points);
            var head = points.Split(' ')[0];
            var request = new RepositoryRequest { Operation = RepositoryOperation.Compare,
                From = first, Head = head, Branch = "main", To = head };
            Assert.Contains("+second", await git.RepositoryAsync(project, request, default));
            request = request with { Operation = RepositoryOperation.Restore };
            File.WriteAllText(file, "unsaved");
            await Assert.ThrowsAsync<InvalidOperationException>(() => git.RepositoryAsync(project, request, default));
            File.WriteAllText(file, "second");
            await git.RepositoryAsync(project, request, default);
            Assert.Equal("first", File.ReadAllText(file));
            await Assert.ThrowsAsync<InvalidOperationException>(() => git.RepositoryAsync(project, request, default));
            Git(root, "switch", "main");
            Assert.Equal("second", File.ReadAllText(file));
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task SurveyUsesTrackedDeclarationsAndSkipsUntrackedFiles()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-survey-");
        try
        {
            var root = folder.FullName;
            Git(root, "init", "-b", "main");
            File.WriteAllText(Path.Combine(root, "Api.csproj"),
                """<Project><ItemGroup><ProjectReference Include="../Domain.csproj" /></ItemGroup></Project>""");
            File.WriteAllText(Path.Combine(root, "Program.cs"), """
                app.MapGet("/quotes", () => 1);
                class RatesContext { public DbSet<Rate> Rates { get; set; } }
                """);
            Git(root, "add", ".");
            File.WriteAllText(Path.Combine(root, "Private.cs"), """app.MapGet("/private", () => 2);""");
            var project = new Project("API", new RepositoryPath(root));
            var settings = new StorageOptions { FilePath = Path.Combine(root, "db") };
            var store = new SqliteStore(Options.Create(settings));
            using var logs = new LoggerFactory();
            await using var board = TestBoard.Create(store, new FakeAgent(), logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
            board.Save(project);
            var report = await board.SurveyAsync(project, "quotes", default);
            Assert.Contains("Api.csproj → Domain", report);
            Assert.Contains("MapGet /quotes", report);
            Assert.Contains("RatesContext → Rates → Rate", report);
            Assert.DoesNotContain("/private", report);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task SurveyDistinguishesLiteralRoutesFromExpressionsAndReportsMixedLanguageFindings()
    {
        var folder = Directory.CreateTempSubdirectory("selkie-routes-");
        try
        {
            var root = folder.FullName;
            Git(root, "init", "-b", "main");
            File.WriteAllText(Path.Combine(root, "Routes.cs"), """
                app.MapGroup("/api");
                app.MapPost("/insert", Handler);
                app.MapPut("/replace", Handler);
                app.MapPatch("/edit", Handler);
                app.MapDelete("/remove", Handler);
                app.MapGet(dynamicPath, Handler);
                app.MapGet();
                app.Start();
                Handler();

                // normal comment
                // TODO review
                [Route("api"), HttpGet("read"), HttpPost, HttpPut, HttpPatch, HttpDelete, McpServerTool, Obsolete]
                class Controller {}
                """ + new string('\n', 510));
            File.WriteAllText(Path.Combine(root, "review.ts"), "// TODO review\nexport function review() {}");
            var sources = new Dictionary<string, string>
            {
                ["Rates.java"] = "class QuoteService {}", ["Rates.kt"] = "fun quoteKotlin() {}",
                ["App.tsx"] = "export function RateView() {}", ["Row.jsx"] = "export const RateRow = 0",
                ["api.js"] = "function quoteJs() {}", ["lib.mjs"] = "export function quoteModule() {}",
                ["read.cjs"] = "function readQuote() {}", ["api.go"] = "func ReadQuote() {}",
                ["lib.rs"] = "pub fn fetch_quote() {}"
            };
            foreach (var source in sources) File.WriteAllText(Path.Combine(root, source.Key), source.Value);
            File.WriteAllText(Path.Combine(root, "main.py"), "def execute(): pass");
            File.WriteAllText(Path.Combine(root, "Excluded.cs"), new string(' ', 200 * 1024) + "app.MapGet(\"/huge\");");
            File.WriteAllText(Path.Combine(root, "Invalid.csproj"), "<!DOCTYPE Project><Project/>");
            File.WriteAllText(Path.Combine(root, "Api.slnx"), "<Solution/>");
            File.WriteAllText(Path.Combine(root, "Api.sln"), "");
            File.WriteAllText(Path.Combine(root, "package.json"), "{}");
            File.WriteAllText(Path.Combine(root, "notes.txt"), "not source");
            Git(root, "add", ".");
            var project = new Project("Routes", new RepositoryPath(root));
            var store = new SqliteStore(Options.Create(new StorageOptions { FilePath = Path.Combine(root, "db") }));
            using var logs = new LoggerFactory();
            await using var board = TestBoard.Create(store, new FakeAgent(), logs.CreateLogger<Board>(),
                new GitRepositoryProbe(), new GitWorkspace(), new StackVerifier());
            board.Save(project);
            var report = await board.SurveyAsync(project, "", default);
            foreach (var route in new[] { "MapGroup /api", "MapPost /insert", "MapPut /replace",
                "MapPatch /edit", "MapDelete /remove", "HttpGet", "HttpPost", "HttpPut", "HttpPatch", "HttpDelete",
                "McpServerTool", "Large file · Routes.cs", "TODO · review.ts", "TODO · Routes.cs" })
                Assert.Contains(route, report);
            foreach (var symbol in new[] { "QuoteService", "quoteKotlin", "RateView", "RateRow", "quoteJs",
                "quoteModule", "readQuote", "ReadQuote", "fetch_quote" })
                Assert.Contains(symbol, report);
            Assert.DoesNotContain("MapGet dynamicPath", report);
            Assert.DoesNotContain("MapGet /huge", report);
            Assert.DoesNotContain("Obsolete ·", report);
        }
        finally
        {
            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task ProfileScopeUsesPendingTrackedAndUntrackedPaths()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Git(root.FullName, "init", "-q");
            var lib = root.CreateSubdirectory("shared lib");
            var source = Path.Combine(lib.FullName, "app.cs");
            File.WriteAllText(source, "v1");
            Git(root.FullName, "add", ".");
            Git(root.FullName, "-c", "user.name=Demo", "-c", "user.email=demo@example.org", "commit", "-qm", "base");
            var project = new Project("Demo", new RepositoryPath(root.FullName))
            {
                Policy = new ExecutionPolicy
                {
                    Languages = new LanguagePlan
                    {
                        Main = new() { Folder = "shared lib" }, AffectedOnly = true,
                        Additional = [new() { Folder = "web", DependsOn = "shared lib" }, new() { Folder = "jobs" }]
                    }
                }
            };
            File.WriteAllText(source, "v2");
            Assert.Equal(["shared lib", "web"], await Scope());
            Git(root.FullName, "add", ".");
            Assert.Equal(["shared lib", "web"], await Scope());
            File.WriteAllText(Path.Combine(root.CreateSubdirectory("jobs").FullName, "run.cs"), "v1");
            Assert.Equal(["shared lib", "web", "jobs"], await Scope());

            async Task<string[]> Scope() =>
                (await GitWorkspace.AffectedAsync(project, CancellationToken.None)).Select(c => c.Folder).ToArray();
        }
        finally
        {
            foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories)) file.IsReadOnly = false;
            root.Delete(true);
        }
    }

    private static void Git(string root, params string[] args)
    {
        var info = new ProcessStartInfo("git")
            { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in args) info.ArgumentList.Add(argument);
        using var git = Process.Start(info)!;
        git.WaitForExit();
        Assert.Equal(0, git.ExitCode);
    }
}
