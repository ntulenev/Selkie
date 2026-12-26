using Selkie.Abstractions;
using Selkie.Models.Projects;
using Selkie.Presentation;

namespace Selkie.Tests;

internal sealed class TestDesktop : IModelCatalog, IDesktopActions, IWorkspaceLibrary, IBoardWorker
{
    public Task<T> RunAsync<T>(Func<T> operation) => Task.FromResult(operation());
    public Task<IReadOnlyList<AgentModel>> ListAsync(CancellationToken token) =>
        Offline ? throw new IOException("Codex offline") : Task.FromResult(Models);

    public IAttachmentStore Attachments => new Persistence.AttachmentStore(
        Microsoft.Extensions.Options.Options.Create(new Persistence.StorageOptions
            { FilePath = Path.Combine(Folder, "board.db") }));
    public WorkspaceData Data { get; } = new();
    public Task SaveDefaultsAsync(WorkspaceData proposed)
    {
        Data.ApplyDefaults(proposed);
        return Task.CompletedTask;
    }

    public Task SaveAsync() => Task.CompletedTask;
    public void RequestSave() { }
    public string? PickRepository() => Folder;
    public IReadOnlyList<string> PickFiles() => [];
    public bool ConfirmDeletion(string title) => Confirm;
    public void ReportError(string message) => throw new InvalidOperationException(message);

    internal required string Folder { get; init; }
    internal IReadOnlyList<AgentModel> Models { get; init; } = [
        new("gpt-5.4", "GPT-5.4", ["low", "medium", "high", "xhigh"], "medium", true),
        new("other", "Other model", ["low", "high"], "low", false)
    ];
    internal bool Offline { get; set; }
    internal bool Confirm { get; set; }
}
