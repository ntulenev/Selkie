using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Selkie.Persistence;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Stores local editor state beside the board using atomic file replacement.
/// </summary>
public sealed class WorkspaceLibrary : IWorkspaceLibrary, IAsyncDisposable
{
    /// <summary>
    /// Loads saved preferences and drafts when available.
    /// </summary>
    /// <param name="storage">
    /// Validated local board location.
    /// </param>
    /// <param name="attachments">
    /// Managed image storage for this workspace.
    /// </param>
    public WorkspaceLibrary(IOptions<StorageOptions> storage, Abstractions.IAttachmentStore attachments)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(attachments);
        Attachments = attachments;
        _path = Path.ChangeExtension(storage.Value.FilePath, ".workspace.json");
        Data = new WorkspaceData();
        if (!File.Exists(_path)) return;
        try
        {
            Data = ReadValidated(_path);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            RecoveryFile = $"{_path}.{Guid.NewGuid():N}.invalid";
            File.Move(_path, RecoveryFile);
        }
    }

    internal static WorkspaceData ReadValidated(string path)
    {
        var data = JsonSerializer.Deserialize<WorkspaceData>(File.ReadAllText(path), _reader)
            ?? throw new JsonException("Missing workspace.");
        data.Validate();
        return data;
    }

    /// <inheritdoc/>
    public async void RequestSave()
    {
        try { await SaveAsync(); }
        catch (Exception error) { WriteFailed?.Invoke(error.GetBaseException().Message); }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        lock (_gate) return new ValueTask(_drain);
    }

    internal event Action<string>? WriteFailed;

    /// <inheritdoc/>
    public async Task SaveDefaultsAsync(WorkspaceData proposed)
    {
        if (_preferences != null) throw new InvalidOperationException("Settings are already being saved.");
        var snapshot = Data.Snapshot();
        snapshot.ApplyDefaults(proposed);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _preferences = completion.Task;
        try
        {
            await QueueAsync(snapshot);
            Data.ApplyDefaults(snapshot);
        }
        finally
        {
            _preferences = null;
            completion.SetResult();
        }
    }

    /// <inheritdoc/>
    public Task SaveAsync()
    {
        // Return the writer's completion directly. Disposal drains the writer before the thread pool
        // necessarily runs continuations for all callers sharing the same snapshot.
        return _preferences == null ? QueueAsync(Data.Snapshot()) : SaveAfterDefaultsAsync();
    }

    private async Task SaveAfterDefaultsAsync()
    {
        // A layout or draft save must never publish unconfirmed settings or overwrite a successful edit.
        while (_preferences is { } pending) await pending;
        await QueueAsync(Data.Snapshot()).ConfigureAwait(false);
    }

    private Task QueueAsync(WorkspaceData snapshot)
    {
        lock (_gate)
        {
            _pending = snapshot;
            _completion ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!_writing)
            {
                _writing = true;
                _drain = Task.Run(Drain);
            }
            return _completion.Task;
        }
    }

    private void Drain()
    {
        while (true)
        {
            WorkspaceData snapshot;
            TaskCompletionSource completion;
            lock (_gate)
            {
                if (_pending == null)
                {
                    _writing = false;
                    return;
                }
                snapshot = _pending;
                completion = _completion!;
                _completion = null;
                _pending = null;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var temporary = _path + ".tmp";
                File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(snapshot, _writer));
                File.Move(temporary, _path, true);
                completion.SetResult();
            }
            catch (Exception error) { completion.SetException(error); }
        }
    }

    public Abstractions.IAttachmentStore Attachments { get; }
    public WorkspaceData Data { get; }

    private static readonly JsonSerializerOptions _reader = StoredIdentifiers.Options(strict: true);
    private static readonly JsonSerializerOptions _writer = StoredIdentifiers.Options();
    private readonly object _gate = new();
    internal string? RecoveryFile { get; }
    private Task? _preferences;
    private Task _drain = Task.CompletedTask;
    private WorkspaceData? _pending;
    private TaskCompletionSource? _completion;
    private bool _writing;
    private readonly string _path;
}
