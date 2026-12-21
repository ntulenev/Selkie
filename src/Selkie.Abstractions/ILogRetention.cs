namespace Selkie.Abstractions;

/// <summary>
/// Removes expired verbose events without affecting audit history.
/// </summary>
public interface ILogRetention
{
    /// <summary>
    /// Removes eligible log entries older than the cutoff.
    /// </summary>
    /// <param name="before">
    /// Exclusive UTC cutoff.
    /// </param>
    int Prune(DateTime before);
}
