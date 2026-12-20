using Microsoft.Extensions.Logging;
using Selkie.Abstractions;
using Selkie.Models.Board;
using Selkie.Models.Projects;

namespace Selkie.Core;

/// <summary>
/// Lifetime and current input channel for a single running task.
/// </summary>
internal sealed class Session
{
    internal CancellationTokenSource Stop { get; } = new();
    internal Task Worker { get; set; } = Task.CompletedTask;
    internal TaskCompletionSource<string>? Pending { get; set; }
}
