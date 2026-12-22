using System.IO;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Models.Board;
using Selkie.Models.Ideas;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;
using Selkie.Persistence;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class BoardRestoreTests
{
    [Theory]
    [InlineData("")]
    [InlineData("board.db")]
    [InlineData("board.workspace.json")]
    [InlineData("board.db,board.db")]
    [InlineData("board.workspace.json,board.workspace.json")]
    public void IncompleteOrDuplicateArchiveIsRejectedBeforeConfirmation(string files)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var archive = new WorkspaceArchive(options, journal);
            archive.Rotate(0);
            archive.Rotate(int.MaxValue);
            archive.Rotate(1);
            Assert.Empty(folder.GetDirectories("Daily"));
            var backup = Path.Combine(folder.FullName, "incomplete.zip");
            using (var zip = ZipFile.Open(backup, ZipArchiveMode.Create))
                foreach (var name in files.Split(',', StringSplitOptions.RemoveEmptyEntries))
                    zip.CreateEntry(name);
            Assert.Throws<IOException>(() => archive.Backup(backup));
            Assert.Throws<InvalidDataException>(() =>
                archive.Stage(backup, _ => throw new InvalidOperationException("Unexpected confirmation")));
            Assert.False(archive.Pending);
            Assert.False(File.Exists(options.Value.FilePath));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("cycle")]
    [InlineData("foreign")]
    [InlineData("idea")]
    [InlineData("orphan")]
    public void RejectsBrokenBoardBeforeStagingOrReplacingLiveData(string fault)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var archive = new WorkspaceArchive(options, journal);
            var live = new SqliteStore(options);
            var original = new Project("Original", new RepositoryPath(folder.FullName));
            live.Save(original);
            var source = folder.CreateSubdirectory("source");
            var path = Path.Combine(source.FullName, "board.db");
            var candidate = new SqliteStore(Options.Create(new StorageOptions { FilePath = path }));
            var project = new Project("Restored", new RepositoryPath(source.FullName));
            candidate.Save(project);
            var first = new WorkItem(project.Id, "One");
            var second = new WorkItem(project.Id, "Two");
            if (fault == "cycle")
                candidate.Save([first.WithDependencies([second.Id]), second.WithDependencies([first.Id])]);
            if (fault == "missing") candidate.Save([first.WithDependencies([second.Id])]);
            if (fault == "foreign")
            {
                candidate.Save(original);
                var other = new WorkItem(original.Id, "External");
                candidate.Save([first.WithDependencies([other.Id]), other]);
            }
            if (fault is "idea" or "orphan")
            {
                var profile = new AgentProfile { Name = "Planner", Instructions = "Plan" };
                candidate.SaveIdea(Idea.Start(project.Id, profile).Next(), [], null);
                using var db = new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=False");
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = fault == "idea"
                    ? "UPDATE Idea SET Draft='invalid-json'"
                    : "UPDATE Idea SET ProjectId='11111111-1111-1111-1111-111111111111'";
                Assert.Equal(1, command.ExecuteNonQuery());
            }
            File.WriteAllText(Path.ChangeExtension(path, "workspace.json"), "{}");
            var backup = Path.Combine(folder.FullName, "candidate.zip");
            ZipFile.CreateFromDirectory(source.FullName, backup);
            Assert.Throws<InvalidDataException>(() => archive.Stage(backup, _ => true));
            Assert.False(archive.Pending);
            File.Copy(backup, options.Value.FilePath + ".restore.zip");
            Assert.Throws<InvalidDataException>(archive.ApplyPending);
            Assert.Equal(original.Id, Assert.Single(live.Projects()).Id);
        }
        finally { folder.Delete(true); }
    }
}
