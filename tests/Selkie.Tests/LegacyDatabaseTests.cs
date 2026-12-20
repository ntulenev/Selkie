using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class LegacyDatabaseTests
{
    [Fact]
    public void ReadsAndUpdatesVersionZeroOneRowsWithoutRecreatingTheDatabase()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "existing.db");
            var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
            var owner = Guid.NewGuid();
            var id = Guid.NewGuid();
            using (var connection = new SqliteConnection(connectionString.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE Project (Id TEXT PRIMARY KEY, Name TEXT, Path TEXT, Model TEXT,
                        Effort TEXT, Instructions TEXT, MaxConcurrency INTEGER);
                    CREATE TABLE WorkItem (Id TEXT PRIMARY KEY, ProjectId TEXT, Title TEXT, Description TEXT,
                        Priority INTEGER, Position INTEGER, Stage INTEGER, Model TEXT, Effort TEXT, Instructions TEXT,
                        CreatedAt TEXT, StartedAt TEXT, CompletedAt TEXT, ThreadId TEXT, Result TEXT, Block INTEGER,
                        Reason TEXT, Attempt INTEGER);
                    CREATE TABLE Entry (Id INTEGER PRIMARY KEY, WorkItemId TEXT, Attempt INTEGER,
                        At TEXT, Source TEXT, Text TEXT);
                    INSERT INTO Project VALUES ($owner, 'Legacy', $path, 'custom', 'high', '', 1);
                    INSERT INTO WorkItem VALUES ($id, $owner, 'Original', '', 2, 1, 3, '', '', '',
                        '2026-01-01', '2026-01-02', '2026-01-03', 'saved', 'Ready', 0, NULL, 1);
                    INSERT INTO Entry VALUES (1, $id, 1, '2026-01-03', 'Agent', 'Ready');
                    """;
                command.Parameters.AddWithValue("$owner", owner);
                command.Parameters.AddWithValue("$id", id);
                command.Parameters.AddWithValue("$path", folder.FullName);
                command.ExecuteNonQuery();
            }
            var options = Options.Create(new StorageOptions { FilePath = path });
            var store = new SqliteStore(options);
            var project = Assert.Single(store.Projects());
            var task = Assert.Single(store.Tasks());
            Assert.Equal(new ProjectId(owner), project.Id);
            Assert.Equal(BranchTemplate.Default, project.BranchPattern);
            Assert.Equal($"feature/selkie-{id:N}", task.Branch);
            Assert.Equal(project.Id, task.ProjectId);
            Assert.Equal(new WorkItemId(id), task.Id);
            Assert.Equal(Stage.Review, task.Stage);
            Assert.Null(task.Workflow);
            Assert.False(task.FullAccess);
            Assert.Empty(task.Attachments);
            Assert.Equal("saved", task.ThreadId);
            Assert.Equal(Priority.High, task.Priority);
            var original = Assert.Single(store.History(task.Id));
            Assert.Null(original.Context);
            var context = new EventContext { ThreadId = "saved", TurnId = "b", Kind = EventKind.Message };
            store.Save([task.Accept()], new Entry
                { WorkItemId = task.Id, Source = "Board", Text = "Accepted", Context = context });
            var reopened = new SqliteStore(options);
            var backup = Assert.Single(folder.GetFiles("*.bak"));
            using var originalDatabase = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = backup.FullName, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            originalDatabase.Open();
            using var check = originalDatabase.CreateCommand();
            check.CommandText = "SELECT Result FROM WorkItem";
            Assert.Equal("Ready", check.ExecuteScalar());
            Assert.Equal("Accepted", Assert.Single(reopened.History(task.Id, original.Id)).Text);
            Assert.Equal(context, Assert.Single(reopened.History(task.Id, original.Id)).Context);
            Assert.Equal(original.Id, Assert.Single(reopened.History(task.Id, limit: 1)).Id);
            Assert.Equal(Stage.Done, Assert.Single(reopened.Tasks()).Stage);
            var profile = new AgentProfile { Name = "Plan", Instructions = "Design", Skills = "design" };
            var plan = new Workflow { Name = "Design", Developer = profile };
            var queued = new WorkItem(project.Id, "Next").WithWorkflow(plan);
            reopened.Save([queued], new Entry { WorkItemId = queued.Id, Source = "Board", Text = "Added" });
            Assert.Equal(plan, new SqliteStore(options).Tasks().Single(t => t.Id == queued.Id).Workflow);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
