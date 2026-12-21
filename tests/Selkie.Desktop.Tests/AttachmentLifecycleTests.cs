using System.IO;
using System.IO.Compression;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Core;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class AttachmentLifecycleTests
{
    [Fact]
    public async Task RecoveryPreviewAndRestoreIncludeAnUnsentReviewAndItsOnlyScreenshot()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var service = new WorkspaceArchive(options, journal);
            var store = new SqliteStore(options);
            var project = new Project("Example", new RepositoryPath(folder.FullName));
            store.Save(project);
            var card = new WorkItem(project.Id, "Review me").Start().Complete("Ready");
            store.Save([card]);
            await using var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            var id = Guid.NewGuid();
            var file = library.Attachments.Create(id, [1, 2, 3]);
            library.Data.Screenshots.Add(id, file.Digest);
            library.Data.ReviewDrafts[card.Id.Value] = new(card.Attempt, "Keep this", [file]);
            await library.SaveAsync();
            var backup = Path.Combine(folder.FullName, "review.zip");
            service.Backup(backup);
            library.Data.ReviewDrafts.Clear();
            library.Data.Screenshots.Clear();
            await library.SaveAsync();
            File.Delete(file.Path);

            Assert.True(service.Stage(backup, preview =>
            {
                Assert.Equal(new RestorePreview(1, 0, 1, 1), preview);
                return true;
            }));
            Assert.False(File.Exists(file.Path));
            service.ApplyPending();
            await using var restored = new WorkspaceLibrary(options, new AttachmentStore(options));
            var draft = restored.Data.ReviewDrafts[card.Id.Value];
            Assert.Equal("Keep this", draft.Text);
            Assert.Equal(file, Assert.Single(draft.Files));
            file.Verify(File.ReadAllBytes(file.Path));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task ChecksCurrentWorkspaceBeforeReplacingAPendingRestoreAndAgainAtStartup()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var options = Options.Create(new StorageOptions { FilePath = Path.Combine(folder.FullName, "board.db") });
            using var journal = new DiagnosticJournal(options);
            var archive = new WorkspaceArchive(options, journal);
            var library = new WorkspaceLibrary(options, new AttachmentStore(options));
            await library.SaveAsync();
            var store = new SqliteStore(options);
            var project = new Project("Live", new RepositoryPath(folder.FullName));
            store.Save(project);
            var older = Path.Combine(folder.FullName, "older.zip");
            archive.Backup(older);
            var id = Guid.NewGuid();
            var file = library.Attachments.Create(id, [1, 2, 3]);
            library.Data.Screenshots.Add(id, file.Digest);
            await library.SaveAsync();
            var task = new WorkItem(project.Id, "Newer").WithAttachments([file]);
            store.Save([task]);
            var newer = Path.Combine(folder.FullName, "newer.zip");
            archive.Backup(newer);
            File.Delete(file.Path);

            var error = Assert.Throws<InvalidDataException>(() => archive.Stage(older, _ => true));
            Assert.Contains("current workspace", error.Message);
            Assert.Contains(file.Name, error.Message);
            Assert.False(archive.Pending);
            Assert.False(File.Exists(file.Path));
            archive.Stage(newer, _ => true);
            Assert.Throws<InvalidDataException>(() => archive.Stage(older, _ => true));
            Assert.True(archive.Pending);
            Assert.Empty(folder.GetFiles("before-restore-*.zip"));
            archive.ApplyPending();
            file.Verify(File.ReadAllBytes(file.Path));

            archive.Stage(older, _ => true);
            File.Delete(file.Path);
            Assert.Throws<InvalidDataException>(archive.ApplyPending);
            Assert.False(archive.Pending);
            Assert.Equal(task.Id, Assert.Single(store.Tasks()).Id);
            Assert.Single(folder.GetFiles("*.failed"));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChecksManagedImageBytesAtExportStagingAndStartup(bool missing)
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
            var id = Guid.NewGuid();
            var file = library.Attachments.Create(id, [1, 2, 3]);
            library.Data.Screenshots.Add(id, file.Digest);
            await library.SaveAsync();
            var external = TaskAttachment.Create(Path.Combine(folder.FullName, "external.txt"), "hello"u8.ToArray());
            store.Save([new WorkItem(project.Id, "One").WithAttachments([file, external])]);
            var backup = Path.Combine(folder.FullName, "backup.zip");
            service.Backup(backup);
            var bad = Path.Combine(folder.FullName, "bad.zip");
            File.Copy(backup, bad);
            using (var zip = ZipFile.Open(bad, ZipArchiveMode.Update))
            {
                Assert.Null(zip.GetEntry(external.Name));
                zip.GetEntry(file.Name)!.Delete();
                if (!missing)
                {
                    using var entry = zip.CreateEntry(file.Name).Open();
                    entry.Write([4, 5, 6]);
                }
            }
            Assert.Throws<InvalidDataException>(() => service.Stage(bad, _ => true));
            Assert.False(service.Pending);
            service.Stage(backup, _ => true);
            File.Copy(bad, options.Value.FilePath + ".restore.zip", true);
            Assert.Throws<InvalidDataException>(service.ApplyPending);
            file.Verify(File.ReadAllBytes(file.Path));
            if (missing) File.Delete(file.Path);
            else File.WriteAllBytes(file.Path, [4, 5, 6]);
            var export = Path.Combine(folder.FullName, "rejected.zip");
            Assert.Throws<InvalidDataException>(() => service.Backup(export));
            Assert.False(File.Exists(export));
            if (!missing)
            {
                Assert.Throws<InvalidDataException>(() => service.Stage(backup, _ => true));
                Assert.False(service.Pending);
                Assert.Equal(new byte[] { 4, 5, 6 }, File.ReadAllBytes(file.Path));
            }
            if (missing)
            {
                service.Stage(backup, _ => true);
                service.ApplyPending();
                file.Verify(File.ReadAllBytes(file.Path));
            }
        }
        finally { folder.Delete(true); }
    }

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
            library.Data.LastProject = project.Id;
            await library.SaveAsync();
            using var logs = new LoggerFactory();
            var desktop = new SampleWorkspace();
            await using var board = TestBoard.Create(store, desktop, logs.CreateLogger<Board>(), desktop,
                new GitWorkspace(), new StackVerifier());
            var screen = new BoardViewModel(board, desktop, desktop, library, desktop);
            var editor = screen.EditIdeas();
            editor.Input = "draft";
            editor.Paste([1, 2, 3]);
            var screenshot = Assert.Single(editor.Files);
            editor.RemoveFileCommand.Execute(screenshot);
            editor.Paste([4, 5, 6]);
            var retained = Assert.Single(editor.Files);
            Assert.True(await editor.SaveAsync());

            var reopened = new BoardViewModel(board, desktop, desktop, library, desktop);
            await reopened.FlushDraftAsync();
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
