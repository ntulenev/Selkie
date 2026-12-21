namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Serializes draft writes on the board dispatcher and retries failed snapshots on later refreshes.
/// </summary>
/// <param name="persist">
/// Saves the current workspace snapshot.
/// </param>
/// <param name="warning">
/// Publishes one nonmodal failure message until the latest version is saved.
/// </param>
internal sealed class DraftAutosave(Func<Task> persist, Action<string> warning)
{
    internal void Changed() => _revision++;

    internal void Request()
    {
        Changed();
        _ = TickAsync();
    }

    internal Task TickAsync()
    {
        if (!_pending.IsCompleted || _saved == _revision || _retryAt > DateTimeOffset.UtcNow)
            return _pending;
        return _pending = SaveAsync(_revision, false);
    }

    internal async Task FlushAsync()
    {
        await _pending;
        // Closing must save other workspace preferences too, even if the draft has not changed.
        Changed();
        do
        {
            var writing = SaveAsync(_revision, true);
            _pending = writing;
            try { await writing; }
            finally
            {
                if (_pending == writing) _pending = Task.CompletedTask;
            }
        }
        while (_saved != _revision);
    }

    private async Task SaveAsync(long revision, bool closing)
    {
        try
        {
            await persist();
            _saved = revision;
            _retryAt = default;
            if (_saved == _revision) warning("");
        }
        catch (Exception error)
        {
            _retryAt = DateTimeOffset.UtcNow + RetryDelay;
            warning(error.GetBaseException().Message);
            if (closing) throw;
        }
    }

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);
    private Task _pending = Task.CompletedTask;
    private DateTimeOffset _retryAt;
    private long _revision;
    private long _saved;
}
