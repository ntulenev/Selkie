using System.IO;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class ReleaseReviewTests : IAsyncLifetime, IVerifier
{
    public ReleaseReviewTests()
    {
        var settings = Options.Create(new StorageOptions { FilePath = Path.Combine(_folder.FullName, "test.db") });
        _library = new WorkspaceLibrary(settings, new AttachmentStore(settings));
        var store = new SqliteStore(settings);
        var project = new Project("Local", new RepositoryPath(_folder.FullName)) { UseWorktrees = true };
        store.Save(project);
        store.Save([new WorkItem(project.Id, "Review").Plan("Experiment / sample").Start(isolated: true).Complete("Done")]);
        _library.Data.LastProject = project.Id;
        var desktop = new SampleWorkspace();
        var provider = DispatchProxy.Create<IGitWorkspace, MergedWorkspace>();
        _git = (MergedWorkspace)provider;
        _git.Checkout = _folder.CreateSubdirectory("integrated").FullName;
        _git.Response = MergedWorkspace.Review with
        {
            Commit = "abcdef123456", TargetCommit = "1234567890",
            Files = [new GitFile("a.cs", "M", "@@ -1 +1 @@\n-old\n+new", true)]
        };
        _board = TestBoard.Create(store, desktop, _logs.CreateLogger<Board>(), desktop, provider, this);
        _screen = new BoardViewModel(_board, desktop, desktop, _library, desktop);
        _screen.SelectCommand.Execute(_board.Snapshot().Single());
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _board.DisposeAsync();
        await _library.DisposeAsync();
        _logs.Dispose();
        _folder.Delete(true);
    }

    [Theory]
    [InlineData("Push", "Pushed")]
    [InlineData("Commit", "Committed")]
    [InlineData("CommitSelected", "Committed")]
    [InlineData("CheckMerge", "No conflicts")]
    [InlineData("Merge", "Merged")]
    [InlineData("MergeAndAccept", "Merged and accepted")]
    public async Task GitActionReflectsReviewedRevision(string operation, string status)
    {
        await _screen.GitCommand.ExecuteAsync("Inspect");
        Assert.Contains("abcdef12", _screen.GitStatus);
        _screen.Files.Single().Included = true;
        await _screen.GitCommand.ExecuteAsync(operation);
        Assert.StartsWith(status, _screen.GitStatus);
        if (operation == "CommitSelected") Assert.Equal(["a.cs"], _git.Expected!.SelectedPaths);
        Assert.Equal(operation == "MergeAndAccept" ? Stage.Done : Stage.Review, _board.Snapshot().Single().Stage);
    }

    [Fact]
    public async Task ConflictsAndOfflinePullsPreserveReviewUntilRefreshFails()
    {
        _git.Response = _git.Response with { Conflicts = "a.cs" };
        await _screen.GitCommand.ExecuteAsync("MergeAndAccept");
        Assert.Contains("conflicts", _screen.GitStatus);
        Assert.Equal(Stage.Review, _board.Snapshot().Single().Stage);
        _git.Fail = true;
        foreach (var action in new[] { "CreatePull", "PullStatus" })
        {
            await _screen.GitCommand.ExecuteAsync(action);
            Assert.Equal("Offline", _screen.GitStatus);
            Assert.Same(_git.Response, _screen.Changes);
        }
        await _screen.GitCommand.ExecuteAsync("Inspect");
        Assert.Null(_screen.Changes);
    }

    [Fact]
    public async Task CleanupKeepsBranchAndReleaseVerificationRechecksTheCheckout()
    {
        var item = _board.Snapshot().Single();
        var verify = new RepositoryRequest { Operation = RepositoryOperation.VerifyRelease };
        await Assert.ThrowsAsync<InvalidOperationException>(() => Request(verify));
        _board.Accept(item.Id);
        _screen.RefreshIfChanged();
        _git.Response = _git.Response with { Removed = true };
        await _screen.GitCommand.ExecuteAsync("Cleanup");
        Assert.Contains("branch retained", _screen.GitStatus);
        Assert.Contains("passed", await Request(verify));
        Assert.Equal(2, _git.RepositoryCalls);
        var revert = new RepositoryRequest { Operation = RepositoryOperation.RevertTask, Card = item };
        await Assert.ThrowsAsync<InvalidOperationException>(() => Request(revert));
        revert = revert with { Card = _board.Snapshot().Single() };
        Assert.Equal(_git.Checkout, await Request(revert));
        _board.Save(new WorkItem(item.ProjectId, "Dependent").WithDependencies([item.Id]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Request(revert));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IntegrationVerifiesTheSeparateCheckoutAndReleasesReservation(bool fail)
    {
        _failVerification = fail;
        var result = await Request(new RepositoryRequest { Operation = RepositoryOperation.Integrate });
        Assert.Contains(fail ? "Verification failed" : "Integrated", result);
        Assert.Equal(_git.Checkout, _verified);
        await Request(new RepositoryRequest { Operation = RepositoryOperation.Points });
        Assert.Equal(2, _git.RepositoryCalls);
    }

    private Task<string> Request(RepositoryRequest request) =>
        _board.RepositoryAsync(_board.Projects().Single(), request, CancellationToken.None);

    Task ICheckProvider.VerifyAsync(Project project, Action<string, string> log, CancellationToken token)
    {
        Assert.True(project.VerifyBuild && project.VerifyTests);
        _verified = project.Path.Value;
        if (_failVerification) throw new IOException("Tests failed");
        log("Tests", "passed");
        return Task.CompletedTask;
    }

    internal BoardViewModel Screen => _screen;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly LoggerFactory _logs = new();
    private readonly Board _board;
    private readonly BoardViewModel _screen;
    private readonly WorkspaceLibrary _library;
    private readonly MergedWorkspace _git;
    private bool _failVerification;
    private string? _verified;
}
