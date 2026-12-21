namespace Selkie.Models.Board;

/// <summary>
/// Defines local scheduling hours, worker ceiling and daily reported usage limit.
/// </summary>
public sealed record MachineLimits
{
    /// <summary>
    /// Rejects invalid worker, token and clock settings.
    /// </summary>
    public void Validate()
    {
        if (Workers is < 0 or > MaxWorkers || DailyTokens < 0 ||
            From is < 0 or >= Hours || To is < 0 or >= Hours)
            throw new ArgumentException("Enter 0–32 workers, non-negative tokens and local hours 0–23.");
    }

    /// <summary>
    /// Checks an inclusive start and exclusive end, including windows crossing midnight.
    /// </summary>
    /// <param name="hour">
    /// Current local hour.
    /// </param>
    public bool Permits(int hour) => From == To || (From < To
        ? hour >= From && hour < To : hour >= From || hour < To);

    public int Workers { get; init; }
    public long DailyTokens { get; init; }
    public int From { get; init; }
    public int To { get; init; }
    public bool Pressure { get; init; }
    private const int Hours = 24;
    private const int MaxWorkers = 32;
}
