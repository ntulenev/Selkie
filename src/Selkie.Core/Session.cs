using Selkie.Abstractions;
using Selkie.Models.Board;

namespace Selkie.Core;

/// <summary>
/// Owns cancellation and at most one outstanding user request per running attempt.
/// </summary>
internal sealed class Session : IDisposable, IExecutionSession
{
    /// <inheritdoc/>
    public void Watch(int option) =>
        Watch(option == 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromMinutes(_minutes[option]));

    internal void Watch(TimeSpan delay)
    {
        _delay = delay;
        _stop.CancelAfter(Waiting ? Timeout.InfiniteTimeSpan : delay);
    }

    /// <inheritdoc/>
    public void Touch()
    {
        if (_delay != Timeout.InfiniteTimeSpan && !Waiting) _stop.CancelAfter(_delay);
    }

    internal Task<HumanReply> WaitAsync()
    {
        Token.ThrowIfCancellationRequested();
        if (_pending != null) throw new InvalidOperationException("A previous request is still open.");
        _stop.CancelAfter(Timeout.InfiniteTimeSpan);
        _pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return _pending.Task.WaitAsync(Token);
    }

    internal void Deliver(HumanReply reply)
    {
        _pending!.SetResult(reply);
        _pending = null;
        Touch();
    }

    internal void Cancel()
    {
        if (Token.IsCancellationRequested) return;
        _stopRequested = true;
        _stop.Cancel();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _pending?.TrySetCanceled();
        _stop.Dispose();
    }

    internal bool IdleExpired => Token.IsCancellationRequested && !_stopRequested;
    internal bool BudgetReached { get; set; }
    public bool Resume { get; init; }
    public string? LastMessage { get; internal set; }
    internal Task Worker { get; set; } = Task.CompletedTask;
    internal CancellationToken Token => _stop.Token;
    public bool Waiting => _pending != null && !Token.IsCancellationRequested;

    private static readonly int[] _minutes = [0, 10, 30, 60];
    private bool _stopRequested;
    private TimeSpan _delay = Timeout.InfiniteTimeSpan;
    private readonly CancellationTokenSource _stop = new();
    private TaskCompletionSource<HumanReply>? _pending;
}
