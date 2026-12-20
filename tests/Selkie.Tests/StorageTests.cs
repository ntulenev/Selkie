using Microsoft.Extensions.Options;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class StorageTests
{
    [Fact]
    public void ReopensBoardWithHistoryAndCascadesDeletion()
    {
        var folder = Directory.CreateTempSubdirectory();
        var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "test.db") });
        var store = new SqliteStore(options);
        var project = new Project("Example", new RepositoryPath(folder.FullName));
        var task = new WorkItem(project.Id, "Run").WithFullAccess(true).Start().Attach("thread").Complete("Ready");
        store.Save(project);
        store.Save([task], new Entry { WorkItemId = task.Id, Source = "agent", Text = "Ready" });

        var reopened = new SqliteStore(options);
        Assert.Equal(project, Assert.Single(reopened.Projects()));
        Assert.Equal(task, Assert.Single(reopened.Tasks()));
        Assert.Equal("Ready", Assert.Single(reopened.History(task.Id)).Text);
        reopened.Delete(task);
        Assert.Empty(store.History(task.Id));
        Assert.Empty(store.Tasks());
        folder.Delete(true);
    }
}
