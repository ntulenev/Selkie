namespace Selkie.Models.Projects;

/// <summary>
/// One result of a preflight inspection.
/// </summary>
/// <param name="Name">
/// Component checked.
/// </param>
/// <param name="Detail">
/// Status or suggested local remedy.
/// </param>
/// <param name="Blocks">
/// Whether starting a turn would be unsafe or impossible.
/// </param>
/// <param name="Warning">
/// Whether the operator should review this non-blocking condition.
/// </param>
public sealed record HealthFinding(string Name, string Detail, bool Blocks = false, bool Warning = false)
{
    public string Status => Blocks ? "Blocked" : Warning ? "Check" : "Ready";
}
