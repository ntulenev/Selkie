using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Selkie.Models.Ideas;
using Selkie.Models.Workflows;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Xunit;

namespace Selkie.Tests;

public sealed class StorageTests
{
    [Theory]
    [InlineData("{bad")]
    [InlineData("null")]
    [InlineData("{}")]
    public void RestoreReadsPastLegacyRowsAndReportsTheCorruptHistoryEntry(string invalid)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "candidate.db");
            var store = new SqliteStore(Options.Create(new StorageOptions { FilePath = path }));
            var project = new Project("Example", new RepositoryPath(folder.FullName));
            var item = new WorkItem(project.Id, "Read history").Start().Complete("done");
            store.Save(project);
            store.Save([item], new Entry { WorkItemId = item.Id, Source = "Board", Text = "Legacy" });
            store.Save([], new Entry
            {
                WorkItemId = item.Id, Source = "Agent", Text = "done",
                Context = new EventContext { ThreadId = "one", TurnId = "two", Kind = EventKind.Message }
            });
            using var db = new SqliteConnection($"Data Source={path};Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = """
                WITH RECURSIVE ids(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM ids WHERE n < 10000)
                INSERT INTO Entry (WorkItemId, Attempt, At, Source, Text, Context)
                SELECT WorkItemId, Attempt, At, Source, Text, Context FROM Entry, ids WHERE Source = 'Agent'
                """;
            Assert.Equal(10000, command.ExecuteNonQuery());
            Assert.Single(DatabaseSnapshot.Validate(path).Tasks);
            command.CommandText = "UPDATE Entry SET Context = $bad WHERE Id = (SELECT MAX(Id) FROM Entry) RETURNING Id";
            command.Parameters.AddWithValue("$bad", invalid);
            var last = Assert.IsType<long>(command.ExecuteScalar());
            var error = Assert.Throws<InvalidDataException>(() => DatabaseSnapshot.Validate(path));
            Assert.Contains($"entry {last}", error.Message);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("DROP TABLE TokenCharge")]
    [InlineData("DROP TRIGGER RecordTokenCharge")]
    [InlineData("INSERT INTO TokenCharge(WorkItemId,At,Context) VALUES('00000000-0000-0000-0000-000000000001','2026-01-01','{bad')")]
    public void RestoreRejectsAnIncompleteOrUnreadableUsageLedger(string change)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "candidate.db");
            _ = new SqliteStore(Options.Create(new StorageOptions { FilePath = path }));
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = change;
                command.ExecuteNonQuery();
            }
            Assert.Throws<InvalidDataException>(() => DatabaseSnapshot.Validate(path));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void UpgradesSchemaSixUsageOnceAndKeepsChargesAfterHistoryDeletion()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "test.db");
            var options = Options.Create(new StorageOptions { FilePath = path });
            var store = new SqliteStore(options);
            var project = new Project("Example", new RepositoryPath(folder.FullName));
            var item = new WorkItem(project.Id, "Read history");
            store.Save(project);
            store.Save([item], new Entry
            {
                WorkItemId = item.Id, Source = "Usage", Text = "Private summary",
                Context = new EventContext { ThreadId = "one", TurnId = "two", Delta = 41 }
            });
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = """
                    DROP TRIGGER RecordTokenCharge;
                    DROP TABLE TokenCharge;
                    DROP INDEX IX_Selkie_AttemptSource;
                    PRAGMA user_version = 6;
                    """;
                command.ExecuteNonQuery();
            }
            store = new SqliteStore(options);
            store.Delete(item);
            var reopened = new SqliteStore(options);
            var charge = Assert.Single(reopened.UsageSince(DateTime.UtcNow.AddDays(-1)));
            Assert.Equal(41, charge.Context!.Delta);
            Assert.Empty(charge.Text);
            Assert.Empty(reopened.History(item.Id));
            Assert.Single(folder.GetFiles("*.bak"));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void TypedPrerequisitesKeepTheSchemaSixGuidList()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "legacy.db");
            var options = Options.Create(new StorageOptions { FilePath = path });
            var project = new Project("Prototype", new RepositoryPath(folder.FullName));
            var first = new WorkItem(project.Id, "One");
            var second = new WorkItem(project.Id, "Two").WithDependencies([first.Id, first.Id]);
            Assert.Throws<ArgumentException>(() => first.WithDependencies([first.Id]));
            Assert.Throws<ArgumentException>(() => first.WithDependencies([null!]));
            var store = new SqliteStore(options);
            store.Save(project);
            store.Save([first, second]);
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "SELECT Dependencies FROM WorkItem WHERE Title='Two'";
                Assert.Equal($"[\"{first.Id.Value:D}\"]", command.ExecuteScalar());
            }
            var restored = new SqliteStore(options).Tasks().Single(item => item.Id == second.Id);
            Assert.Equal(first.Id, Assert.Single(restored.Dependencies));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void SchemaFiveUpgradeKeepsNotesAndResultsAndSavesMemoryAtomically()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "memory.db");
            var options = Options.Create(new StorageOptions { FilePath = path });
            var project = new Project("Trade", new RepositoryPath(folder.FullName))
                { Policy = new ExecutionPolicy { Memory = "Legacy notes" } };
            var original = new WorkItem(project.Id, "Rates").Start().Complete("Rate cache ready.").Accept();
            var store = new SqliteStore(options);
            store.Save(project);
            store.Save([original]);
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "ALTER TABLE WorkItem DROP COLUMN SummaryOverride; PRAGMA user_version=5";
                command.ExecuteNonQuery();
            }
            store = new SqliteStore(options);
            Assert.Single(folder.GetFiles("*.bak"));
            Assert.Equal("Legacy notes", Assert.Single(store.Projects()).Policy.Memory);
            Assert.False(Assert.Single(store.Projects()).Policy.Knowledge.ShareSummaries);
            Assert.Equal("Rate cache ready.", TaskSummary.Automatic(Assert.Single(store.Tasks())));
            var decision = new ArchitectureDecision { Title = "UTC", Reason = "Avoid DST" };
            var knowledge = new ProjectMemory { Architecture = "API and worker", Decisions = [decision] };
            var revision = project with { Policy = project.Policy with { Knowledge = knowledge } };
            var edited = original.Annotate("Cache in memory");
            var missing = new WorkItem(project.Id, "Missing").Start().Complete("Missing").Accept().Annotate("");
            Assert.Throws<Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException>(() =>
                store.SaveMemory(revision, [edited, missing]));
            Assert.Null(Assert.Single(store.Tasks()).SummaryOverride);
            Assert.Empty(Assert.Single(store.Projects()).Policy.Knowledge.Architecture);
            store.SaveMemory(revision, [edited]);
            store = new SqliteStore(options);
            Assert.Equal(decision, Assert.Single(Assert.Single(store.Projects()).Policy.Knowledge.Decisions));
            Assert.Equal("Cache in memory", Assert.Single(store.Tasks()).SummaryOverride);
            Assert.Equal(original.Result, Assert.Single(store.Tasks()).Result);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void SummariesExcludeFencedCodeAndRespectTaskTransitions()
    {
        var review = new WorkItem(ProjectId.New(), "Rates").Start()
            .Complete("# Result\n~~~\ncode\n~~~\n- **Cached** rates\n> feedback\nTests passed");
        Assert.Throws<InvalidOperationException>(() => review.Annotate("early"));
        var done = review.Accept();
        var threaded = new WorkItem(ProjectId.New(), "Quotes").Start().Attach("thread").Complete("Result").Accept();
        Assert.Null(threaded.Annotate("First answer").Reopen().RequestChanges("Revise").SummaryOverride);
        Assert.Equal("", threaded.Annotate("").Reopen().RequestChanges("Revise").SummaryOverride);
        Assert.Equal("Cached rates Tests passed", TaskSummary.Automatic(done));
        Assert.Throws<ArgumentException>(() => done.Annotate(new string('a', TaskSummary.MAX_LENGTH + 1)));
        Assert.Throws<ArgumentException>(() => new ArchitectureDecision { Title = "Use UTC", Reason = "" }.Validate());
        Assert.Throws<ArgumentException>(() => new ProjectMemory
            { Architecture = new string('a', ProjectMemory.MAX_ARCHITECTURE + 1) }.Validate());
    }

    [Fact]
    public void UpgradeFromFourPreservesDraftAndRejectsDuplicateApprovalAtomically()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "test.db");
            var options = Options.Create(new StorageOptions { FilePath = path });
            var project = new Project("Lab", new RepositoryPath(folder.FullName));
            new SqliteStore(options).Save(project);
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "DROP TABLE Idea; PRAGMA user_version=4";
                command.ExecuteNonQuery();
            }
            var store = new SqliteStore(options);
            var idea = Idea.Start(project.Id, new AgentProfile { Name = "Architect", Instructions = "Ask questions" });
            idea = (idea with
            {
                Draft = idea.Draft with
                {
                    Input = "Unsent", Messages = [new IdeaMessage { Speaker = "You", Text = "A tool" }],
                    Proposal = [new IdeaTask { Title = "First", Description = "Implement", Criteria = "Test" }]
                }
            }).Next();
            store.SaveIdea(idea, [], null);
            var copy = Assert.Single(new SqliteStore(options).Ideas(project.Id));
            Assert.Equal(idea.Id, copy.Id);
            Assert.Equal("Unsent", copy.Draft.Input);
            Assert.Equal("A tool", copy.Draft.Messages.Single().Text);
            var task = copy.Draft.Proposal.Single().Build(project.Id, []);
            store.SaveIdea(copy.Next(), [task], null);
            Assert.Throws<InvalidOperationException>(() => store.SaveIdea(idea.Next(),
                [new WorkItem(project.Id, "Duplicate")], project with { QueuePaused = true }));
            Assert.Equal(task.Id, Assert.Single(store.Tasks()).Id);
            Assert.False(store.Projects().Single().QueuePaused);
            Assert.Single(folder.GetFiles("*.bak"));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void PrunesOnlyOldVerboseTracesOfAcceptedTasks()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "test.db") });
            var store = new SqliteStore(options);
            var project = new Project("Example", new RepositoryPath(folder.FullName));
            var done = new WorkItem(project.Id, "Done").Start().Complete("Ready").Accept();
            var active = new WorkItem(project.Id, "Active").Start();
            store.Save(project);
            store.Save([done, active]);
            var old = DateTime.UtcNow.AddDays(-40);
            foreach (var task in new[] { done, active })
                foreach (var source in new[] { "Output", "Agent", "Request", "Board", "Workflow", "Usage" })
                    store.Save([], new Entry { WorkItemId = task.Id, Source = source, At = old, Text = source });
            store.Save([], new Entry { WorkItemId = done.Id, Source = "Output", Text = "Recent" });
            Assert.Equal(1, store.Prune(DateTime.UtcNow.AddDays(-30)));
            Assert.Equal(6, store.History(active.Id).Count);
            Assert.Equal(6, store.History(done.Id).Count);
            Assert.Equal("Recent", store.History(done.Id).Last().Text);
        }
        finally { folder.Delete(true); }
    }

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
            Assert.Equal(7L, command.ExecuteScalar());
            command.CommandText = "DROP INDEX IX_Selkie_History; ALTER TABLE Project DROP COLUMN Policy; PRAGMA user_version = 1";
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
        var project = new Project("Example", new RepositoryPath(folder.FullName))
            { Policy = new ExecutionPolicy { Corrections = 1, RequireSandbox = true } };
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
