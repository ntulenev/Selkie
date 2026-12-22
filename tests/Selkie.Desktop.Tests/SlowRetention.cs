using System.IO;
using Selkie.Abstractions;

namespace Selkie.Desktop.Tests;

internal sealed class SlowRetention : ILogRetention
{
    public int Prune(DateTime before)
    {
        Started.SetResult();
        Release.Wait(TimeSpan.FromSeconds(15));
        throw new IOException("Store unavailable");
    }

    internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal ManualResetEventSlim Release { get; } = new();
}
