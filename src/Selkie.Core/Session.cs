using Selkie.Models.Board;

namespace Selkie.Core;

/// <summary>
/// Owns cancellation and at most one outstanding user request per running attempt.
/// </summary>
internal sealed class Session : IDisposable
{
    internal Task<HumanReply> WaitAsync()
    {
        Token.ThrowIfCancellationRequested();
        if (_pending != null) throw new InvalidOperationException("A previous request is still open.");
        _pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return _pending.Task.WaitAsync(Token);
    }

    internal void Deliver(HumanReply reply)
    {
        _pending!.SetResult(reply);
        _pending = null;
    }

    internal void Cancel() => _stop.Cancel();

    /// <inheritdoc/>
    public void Dispose()
    {
        _pending?.TrySetCanceled();
        _stop.Dispose();
    }

    internal string? LastMessage { get; set; }
    internal Task Worker { get; set; } = Task.CompletedTask;
    internal CancellationToken Token => _stop.Token;
    internal bool Waiting => _pending != null && !Token.IsCancellationRequested;

    private readonly CancellationTokenSource _stop = new();
    private TaskCompletionSource<HumanReply>? _pending;
}
