namespace Selkie.Core;

/// <summary>
/// Finishes a group of board changes when the writer leaves a scheduler transition.
/// </summary>
/// <param name="finish">
/// Callback that publishes any committed changes when the outermost scope ends.
/// </param>
internal readonly ref struct PublicationScope(Action finish)
{
    internal void Dispose() => finish();
}
