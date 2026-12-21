namespace Selkie.App.Hosting;

/// <summary>
/// Counts validated records and referenced images in the exact copy awaiting restore approval.
/// </summary>
/// <param name="Tasks">
/// Board tasks across all projects.
/// </param>
/// <param name="Ideas">
/// Saved architect discussions.
/// </param>
/// <param name="Drafts">
/// Unsent task editor and follow-up drafts.
/// </param>
/// <param name="Images">
/// Distinct managed screenshots.
/// </param>
internal sealed record RestorePreview(int Tasks, int Ideas, int Drafts, int Images);
