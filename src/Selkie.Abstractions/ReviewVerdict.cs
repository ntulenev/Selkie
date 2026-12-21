namespace Selkie.Abstractions;

/// <summary>
/// Structured outcome of an independent workflow review.
/// </summary>
/// <param name="Passed">
/// Whether the reviewer approved the result.
/// </param>
/// <param name="Summary">
/// Evidence supplied by the reviewer.
/// </param>
public sealed record ReviewVerdict(bool Passed, string Summary);
