using System.IO.Compression;
using System.IO;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation;
using Selkie.Persistence;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class WorkspaceValidationTests
{
    [Fact]
    public void NotesRequireAnOwnerAndACompleteLineReferenceButAllowBlankSourceLines()
    {
        var note = new ReviewNote(WorkItemId.New(), "App.cs", "aabbcc", "After", 1, "", "Remove the blank line");
        var data = new WorkspaceData { ReviewNotes = [note, note with { Side = "Before" }] };
        data.Validate();
        foreach (var invalid in new[]
        {
            note with { TaskId = null! }, note with { Path = "" }, note with { Revision = null! },
            note with { Side = "unknown" }, note with { Line = 0 }, note with { Source = null! },
            note with { Comment = " " }
        })
        {
            data.ReviewNotes = [invalid];
            Assert.Throws<ArgumentException>(data.Validate);
        }
    }

    [Fact]
    public async Task MissingNoteOwnerIsPreservedForRecoveryAndCannotReplaceAScheduledRestore()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var db = Path.Combine(root.FullName, "board.db");
            var options = Options.Create(new StorageOptions { FilePath = db });
            var store = new SqliteStore(options);
            var project = new Project("Original", new RepositoryPath(root.FullName));
            store.Save(project);
            var config = Path.ChangeExtension(db, "workspace.json");
            var damaged = """
                {"ReviewNotes":[{"Line":12,"Path":"Sample.cs","Revision":"abc","Side":"After",
                "Source":"x","Comment":"Review"}]}
                """;
            File.WriteAllText(config, damaged);
            await using var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            Assert.Equal(damaged, File.ReadAllText(Assert.IsType<string>(library.RecoveryFile)));
            Assert.Empty(library.Data.ReviewNotes);
            library.Data.RetentionDays = 30;
            await library.SaveAsync();
            using var journal = new DiagnosticJournal(options);
            var archive = new WorkspaceArchive(options, journal);
            var backup = Path.Combine(root.FullName, "sample.zip");
            archive.Backup(backup);
            Assert.True(archive.Stage(backup, _ => true));
            var pending = db + ".restore.zip";
            var previous = File.ReadAllBytes(pending);
            using (var zip = ZipFile.Open(backup, ZipArchiveMode.Update))
            {
                zip.GetEntry("board.workspace.json")!.Delete();
                using var writer = new StreamWriter(zip.CreateEntry("board.workspace.json").Open());
                writer.Write(damaged);
            }
            var previewed = false;
            Assert.Throws<InvalidDataException>(() => archive.Stage(backup, _ => previewed = true));
            Assert.False(previewed);
            Assert.Equal(previous, File.ReadAllBytes(pending));
            Assert.Equal(project.Id, Assert.Single(store.Projects()).Id);
            Assert.Equal(30, WorkspaceLibrary.ReadValidated(config).RetentionDays);
        }
        finally { root.Delete(true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecoversInterruptedRestoreOnEitherSideOfTheCommitPoint(bool committed)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "board.db");
            var options = Options.Create(new StorageOptions { FilePath = path });
            using var journal = new DiagnosticJournal(options);
            var service = new WorkspaceArchive(options, journal);
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            var store = new SqliteStore(options);
            var project = new Project("Original", new RepositoryPath(folder.FullName));
            store.Save(project);
            library.Data.RetentionDays = 30;
            await library.SaveAsync();
            var pending = path + ".restore.zip";
            service.Backup(pending + ".rollback");
            library.Data.RetentionDays = 7;
            await library.SaveAsync();
            store.Save(new Project("Incoming", RepositoryPath.NewChild(folder.FullName, "new")));
            Assert.True(service.Pending);
            Assert.Throws<InvalidOperationException>(service.Cancel);
            if (committed) service.ApplyPending();
            else
            {
                // A damaged candidate cannot be reapplied after rollback.
                File.WriteAllText(pending, "truncated");
                Assert.Throws<InvalidDataException>(service.ApplyPending);
            }
            Assert.False(service.Pending);
            service.ApplyPending();
            Assert.Single(folder.GetFiles("before-restore-*.zip"));
            Assert.Equal(committed ? 2 : 1, new SqliteStore(options).Projects().Count);
            Assert.Equal(committed ? 7 : 30, new WorkspaceLibrary(options, new AttachmentStore(options)).Data.RetentionDays);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(1000)]
    public async Task SavesFrozenCollectionsAndDrainsTheNewestOfRapidWorkspaceChanges(int count)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            var project = ProjectId.New();
            library.Data.Launches[project] = [new() { Command = "dotnet run" }];
            var saves = new List<Task>();
            for (var index = 0; index < count; index++)
            {
                library.Data.Scenarios[project] = $"text Step {index}";
                saves.Add(library.SaveAsync());
            }
            library.Data.Launches[project].Clear();
            library.Data.Scenarios.Clear();
            await library.DisposeAsync();
            Assert.All(saves, save => Assert.True(save.IsCompletedSuccessfully));
            await using var reopened = new WorkspaceLibrary(options, new AttachmentStore(options));
            Assert.Equal("dotnet run", Assert.Single(reopened.Data.Launches[project]).Command);
            Assert.Equal($"text Step {count - 1}", reopened.Data.Scenarios[project]);
            Assert.Empty(folder.GetFiles("*.tmp"));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task ReadsAndWritesLegacyWorkspaceGuidValuesAndDictionaryKeys()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "board.db");
            var project = ProjectId.New();
            var task = Selkie.Models.Board.WorkItemId.New();
            var settings = Path.ChangeExtension(path, "workspace.json");
            var options = Options.Create(new StorageOptions { FilePath = path });
            File.WriteAllText(settings, $$"""
                {
                  "LastProject": "{{project.Value}}",
                  "Scenarios": { "{{project.Value}}": "exists body" },
                  "Launches": { "{{project.Value}}": [{"Command":"dotnet run"}] },
                  "Archived": ["{{task.Value}}"]
                }
                """);
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            Assert.Equal(project, library.Data.LastProject);
            Assert.Contains(task, library.Data.Archived);
            Assert.Equal("dotnet run", Assert.Single(library.Data.Launches[project]).Command);
            await library.SaveAsync();
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settings));
            Assert.Equal(project.Value, json.RootElement.GetProperty("LastProject").GetGuid());
            Assert.Equal(task.Value, json.RootElement.GetProperty("Archived")[0].GetGuid());
            Assert.Equal("exists body", json.RootElement.GetProperty("Scenarios").GetProperty(
                project.Value.ToString("D")).GetString());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task RestoreRejectsNullLaunchesBeforeScheduling()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var service = new WorkspaceArchive(options, journal);
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            File.WriteAllText(Path.ChangeExtension(options.Value.FilePath, "workspace.json"),
                """{"Launches":null}""");
            var store = new SqliteStore(options);
            var project = new Project("Backup", new RepositoryPath(folder.FullName));
            store.Save(project);
            var backup = Path.Combine(folder.FullName, "snapshot.zip");
            Assert.Throws<InvalidDataException>(() => service.Backup(backup));
            using (var zip = System.IO.Compression.ZipFile.Open(backup, System.IO.Compression.ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(options.Value.FilePath, "board.db");
                zip.CreateEntryFromFile(Path.ChangeExtension(options.Value.FilePath, "workspace.json"),
                    "board.workspace.json");
            }
            library.Data.Launches = [];
            await library.SaveAsync();
            Assert.Throws<InvalidDataException>(() => service.Stage(backup, _ => true));
            Assert.False(service.Pending);
            Assert.Empty(new WorkspaceLibrary(options, new AttachmentStore(options)).Data.Launches);
            Assert.Equal(project.Id, Assert.Single(store.Projects()).Id);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("{}", true)]
    [InlineData("""{"Starters":[null]}""", false)]
    [InlineData("""{"Launches":{"00000000-0000-0000-0000-000000000001":[null]}}""", false)]
    [InlineData("""{"Scenarios":{"00000000-0000-0000-0000-000000000001":null}}""", false)]
    public void DistinguishesLegacyDefaultsFromCorruptCollections(string json, bool valid)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "board.db");
            File.WriteAllText(Path.ChangeExtension(path, "workspace.json"), json);
            var options = Options.Create(new StorageOptions { FilePath = path });
            var data = new WorkspaceLibrary(options, new AttachmentStore(options)).Data;
            Assert.Empty(data.Starters);
            Assert.Empty(data.Scenarios);
            Assert.Empty(data.Launches);
            Assert.Equal(valid, folder.GetFiles("*.invalid").Length == 0);
        }
        finally { folder.Delete(true); }
    }
}
