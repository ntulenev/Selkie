using System.Reflection;
using Selkie.Abstractions;

namespace Selkie.Desktop.Tests;

public class SlowStore : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "Save" && (PauseOnSource == null
            ? Interlocked.Increment(ref _writes) == PauseOnWrite
            : args?.LastOrDefault() is Selkie.Models.Board.Entry entry && entry.Source == PauseOnSource))
        {
            Inside.TrySetResult();
            if (!Release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
        }
        return method.Invoke(Inner, args);
    }

    public string? PauseOnSource { get; set; }
    public int PauseOnWrite { get; set; } = 1;
    public IBoardStore Inner { get; set; } = null!;
    public TaskCompletionSource Inside { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ManualResetEventSlim Release { get; } = new();
    private int _writes;
}
