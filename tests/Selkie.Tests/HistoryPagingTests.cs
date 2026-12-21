using Selkie.Abstractions;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Tests;

public sealed class HistoryPagingTests : IGitHistory
{
    [Fact]
    public async Task ChangedPageBoundaryPreservesVisibleCommitsUntilReload()
    {
        var history = Create();
        try
        {
            await history.RefreshCommand.ExecuteAsync(null);
            Assert.Equal(2, history.Rows.Count);
            _moved = true;
            await history.OlderCommand.ExecuteAsync(null);
            Assert.StartsWith("History changed", history.Status);
            Assert.Equal(2, history.Rows.Count);
            _moved = false;
            await history.OlderCommand.ExecuteAsync(null);
            Assert.Equal(3, history.Rows.Count);
            Assert.False(history.More);
            await history.OlderCommand.ExecuteAsync(null);
            Assert.Equal(3, history.Rows.Count);
            history.Query = "missing";
            Assert.Contains("No matches", history.Status);
            history.Query = "older";
            Assert.Equal("older", history.Selected!.Commit.Subject);
            history.Query = "e";
            history.PreviousCommand.Execute(null);
            history.NextCommand.Execute(null);
            Assert.Equal("older", history.Selected!.Commit.Subject);
            foreach (var option in Enum.GetValues<CommitField>())
            {
                history.SearchField = option;
                Assert.NotEmpty(history.SearchHint);
            }
            history.SearchField = CommitField.Author;
            history.SearchTerm = "dev";
            await history.SearchRepositoryCommand.ExecuteAsync(null);
            Assert.Equal(0, history.GraphWidth);
            Assert.Contains("dev", history.Status);
            history.SearchTerm = " ";
            await history.SearchRepositoryCommand.ExecuteAsync(null);
            Assert.True(history.GraphWidth > 0);
            _unavailable = true;
            await history.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(history.Rows);
            Assert.Equal("Offline", history.Status);
            await WaitFor(() => history.WorkingTree.Contains("Status unavailable"));
        }
        finally { history.Close(); }
        await history.RefreshCommand.ExecuteAsync(null);
        await history.NextFilesCommand.ExecuteAsync(null);
        await history.ClearFilterCommand.ExecuteAsync(null);
        Assert.Empty(history.Rows);
    }

    [Fact]
    public async Task FilePagesAndFailedFiltersResetStalePatchAndPagingButtons()
    {
        var history = Create();
        try
        {
            await history.RefreshCommand.ExecuteAsync(null);
            await WaitFor(() => history.Truncated && history.WorkingTree.StartsWith("Showing first"));
            Assert.True(history.HasNextFiles);
            await history.PreviousFilesCommand.ExecuteAsync(null);
            Assert.False(history.HasPreviousFiles);
            await history.LastFilesCommand.ExecuteAsync(null);
            Assert.True(history.HasPreviousFiles);
            Assert.False(history.HasNextFiles);
            Assert.Equal("file500", Assert.Single(history.Files).Path);
            await history.PreviousFilesCommand.ExecuteAsync(null);
            Assert.Equal("file250", history.Files[0].Path);
            await history.NextFilesCommand.ExecuteAsync(null);
            Assert.Equal("file500", history.Files[0].Path);
            history.FileFilter = "none";
            await history.FilterFilesCommand.ExecuteAsync(null);
            Assert.Equal("No matching paths", history.Detail);
            Assert.False(history.Truncated);
            Assert.False(history.ShowFilePaging);
            Assert.Empty(history.Patch);
            history.FileFilter = "broken";
            await history.FilterFilesCommand.ExecuteAsync(null);
            Assert.Equal("Files unavailable", history.Detail);
            _unavailable = true;
            await history.ClearFilterCommand.ExecuteAsync(null);
            await WaitFor(() => history.Patch == "Patch unavailable");
            Assert.NotEmpty(history.Files);
        }
        finally { history.Close(); }
    }

    private ProjectHistory Create() => new(this, new Project("History", new RepositoryPath(Path.GetTempPath())));

    private static async Task WaitFor(Func<bool> done)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done()) await Task.Delay(10, limit.Token);
    }

    Task<GitStatus> IGitHistory.StatusAsync(RepositoryPath path, CancellationToken token) =>
        _unavailable ? throw new IOException("Offline") :
            Task.FromResult(new GitStatus { Checkout = "main", Pending = ["M README.md"], More = true });

    Task<GitTimeline> IGitHistory.TimelineAsync(RepositoryPath path, bool current, int skip, int limit,
        CancellationToken token, CommitSearch? search)
    {
        if (_unavailable) throw new IOException("Offline");
        static GitCommit Commit(char id, string subject) => new()
        {
            Id = new string(id, 40), Parents = [], Author = "dev", Authored = DateTimeOffset.UtcNow,
            References = "", Subject = subject
        };
        return Task.FromResult(new GitTimeline
        {
            More = skip == 0,
            Commits = skip == 0 ? [Commit('a', "newer"), Commit('b', "middle")] :
                [Commit(_moved ? 'd' : 'b', "middle"), Commit('c', "older")]
        });
    }

    Task<GitChangePage> IGitHistory.FilesAsync(RepositoryPath path, GitCommit commit, CancellationToken token,
        int offset, string filter, string? directory)
    {
        if (filter == "broken") throw new IOException("Files unavailable");
        var total = filter.Length > 0 ? 0 : 501;
        return Task.FromResult(new GitChangePage
        {
            Total = total, Directories = new Dictionary<string, int> { ["src"] = total },
            Files = Enumerable.Range(0, total).Skip(offset).Take(GitChangePage.SIZE)
                .Select(i => new GitChange { Path = $"file{i}", Status = "M", Previous = null }).ToArray()
        });
    }

    Task<GitPatch> IGitHistory.PatchAsync(RepositoryPath path, GitCommit commit, GitChange file, CancellationToken token) =>
        _unavailable ? throw new IOException("Patch unavailable") :
            Task.FromResult(new GitPatch { Text = "+code", Truncated = true });

    private bool _moved;
    private bool _unavailable;
}
