using System.IO.Compression;
using System.IO;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class WorkspaceValidationTests
{
    [Fact]
    public void ReadsAndWritesLegacyWorkspaceGuidValuesAndDictionaryKeys()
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
            library.Save();
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settings));
            Assert.Equal(project.Value, json.RootElement.GetProperty("LastProject").GetGuid());
            Assert.Equal(task.Value, json.RootElement.GetProperty("Archived")[0].GetGuid());
            Assert.Equal("exists body", json.RootElement.GetProperty("Scenarios").GetProperty(
                project.Value.ToString("D")).GetString());
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void RestoreRejectsNullLaunchesBeforeScheduling()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var service = new WorkspaceArchive(options, journal);
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            library.Data.Launches = null!;
            library.Save();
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
            library.Save();
            Assert.Throws<InvalidDataException>(() => service.Stage(backup));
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
