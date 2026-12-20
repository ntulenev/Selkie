using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class StorageTests
{
    [Fact]
    public void UpgradesOnceAndRejectsFutureSchemasWithoutEditingThem()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "test.db");
            var options = Options.Create(new StorageOptions { FilePath = path });
            _ = new SqliteStore(options);
            using var db = new SqliteConnection($"Data Source={path};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            Assert.Equal(2L, command.ExecuteScalar());
            command.CommandText = "DROP INDEX IX_Selkie_History; PRAGMA user_version = 1";
            command.ExecuteNonQuery();
            _ = new SqliteStore(options);
            _ = new SqliteStore(options);
            Assert.Single(folder.GetFiles("*.bak"));
            command.CommandText = "SELECT COUNT(*) FROM pragma_index_list('Entry') WHERE name = 'IX_Selkie_History'";
            Assert.Equal(1L, command.ExecuteScalar());
            command.CommandText = "PRAGMA user_version = 99";
            command.ExecuteNonQuery();
            Assert.Throws<InvalidDataException>(() => new SqliteStore(options));
            command.CommandText = "PRAGMA user_version";
            Assert.Equal(99L, command.ExecuteScalar());
        }
        finally { folder.Delete(true); }
    }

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
