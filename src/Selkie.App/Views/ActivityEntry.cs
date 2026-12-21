namespace Selkie.App.Views;

/// <summary>
/// Defers detail text and navigation until the operator chooses a row.
/// </summary>
internal sealed record ActivityEntry
{
    public string When => At.ToLocalTime().ToString("ddd, dd MMM yyyy   HH:mm");
    public required DateTime At { get; init; }
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public required Func<string> Body { get; init; }
    public required Action Open { get; init; }
}
