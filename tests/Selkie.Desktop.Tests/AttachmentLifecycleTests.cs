using System.IO;
using System.IO.Compression;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class AttachmentLifecycleTests
{
    [Fact]
    public async Task ExportsOnlyReferencedScreenshots()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var service = new WorkspaceArchive(options, journal);
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            var store = new SqliteStore(options);
            var project = new Project("Backup", new RepositoryPath(folder.FullName));
            store.Save(project);
            library.Data.LastProject = project.Id.Value;
            library.Save();
            using var logs = new LoggerFactory();
            var desktop = new SampleWorkspace();
            await using var board = new Board(store, desktop, logs.CreateLogger<Board>(), desktop,
                new GitWorkspace(), new DotNetVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, library, desktop);
            var editor = screen.EditIdeas();
            editor.Input = "draft";
            editor.Paste([1, 2, 3]);
            var screenshot = Assert.Single(editor.Files);
            editor.RemoveFileCommand.Execute(screenshot);
            editor.Paste([4, 5, 6]);
            var retained = Assert.Single(editor.Files);
            Assert.True(await editor.SaveAsync());

            _ = new BoardViewModel(board, desktop, desktop, library, desktop);
            var unknown = Path.Combine(Path.GetDirectoryName(retained.Path)!, $"Screenshot-{Guid.NewGuid():N}.png");
            File.WriteAllBytes(unknown, [7]);
            var backup = Path.Combine(folder.FullName, "snapshot.zip");
            service.Backup(backup);
            using var zip = ZipFile.OpenRead(backup);
            Assert.True(File.Exists(unknown));
            Assert.Null(zip.GetEntry(Path.GetFileName(unknown)));
            Assert.False(File.Exists(screenshot.Path));
            Assert.Null(zip.GetEntry(Path.GetFileName(screenshot.Path)));
            Assert.NotNull(zip.GetEntry(Path.GetFileName(retained.Path)));
        }
        finally { folder.Delete(true); }
    }
}
