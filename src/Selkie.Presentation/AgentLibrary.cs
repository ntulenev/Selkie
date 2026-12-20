using Selkie.Models.Workflows;

namespace Selkie.Presentation;

/// <summary>
/// Local reusable profiles and workflow templates, independent of snapshots already assigned to tasks.
/// </summary>
public sealed record AgentLibrary
{
    internal static AgentLibrary Defaults()
    {
        var architect = new AgentProfile
        {
            Name = "Architect",
            Instructions = "Inspect the codebase. Propose a design, boundaries, risks and a small implementation plan."
        };
        var developer = new AgentProfile
        {
            Name = "Developer", Access = ProfileAccess.Task,
            Instructions = "Implement the task in the current checkout. Follow repository conventions, add focused " +
                "tests and report what changed, what you verified and any remaining risks."
        };
        var reviewer = new AgentProfile
        {
            Name = "Reviewer",
            Instructions = "Review the diff for defects, regressions and violations of architectural boundaries. " +
                "Give file references and actionable fixes for blocking issues."
        };
        var qa = new AgentProfile
        {
            Name = "QA Engineer",
            Instructions = "Check acceptance criteria and regression coverage. Inspect project check output. " +
                "Distinguish executed tests from inspection. Explain failures and missing evidence."
        };
        var docs = new AgentProfile
        {
            Name = "Documentation", Access = ProfileAccess.Workspace,
            Instructions = "Update only relevant README, API documentation and changelog entries. Verify examples."
        };
        var release = new AgentProfile
        {
            Name = "Release Manager",
            Instructions = "Recommend a semantic version, draft release notes and list outstanding release checks. " +
                "Do not change files, create tags or publish anything."
        };
        var delivery = new Workflow
        {
            Name = "Feature delivery", Architect = architect, Developer = developer, Reviewer = reviewer,
            Quality = qa, Release = release, ApprovePlan = true
        };
        return new AgentLibrary
        {
            Profiles = [architect, developer, reviewer, qa, docs, release],
            Workflows = [delivery, new Workflow { Name = "Implement and review", Developer = developer,
                Reviewer = reviewer }]
        };
    }

    /// <summary>
    /// Checks references before restoring a shared library from disk.
    /// </summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Profiles);
        ArgumentNullException.ThrowIfNull(Workflows);
        if (Profiles.Length == 0 || Workflows.Length == 0 || Profiles.Any(p => p == null) ||
            Workflows.Any(w => w == null)) throw new ArgumentException("Keep at least one profile and workflow.");
        if (Profiles.DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Count() != Profiles.Length ||
            Workflows.DistinctBy(w => w.Name, StringComparer.OrdinalIgnoreCase).Count() != Workflows.Length)
            throw new ArgumentException("Use unique profile and workflow names.");
        foreach (var profile in Profiles) profile.Validate();
        foreach (var flow in Workflows)
        {
            flow.Validate();
            if (new[] { flow.Developer, flow.Architect, flow.Documentation, flow.Reviewer, flow.Quality, flow.Release }
                .Any(p => p != null && !Profiles.Contains(p)))
                throw new ArgumentException($"Missing profile in {flow.Name}.");
        }
    }

    public required AgentProfile[] Profiles { get; init; }
    public required Workflow[] Workflows { get; init; }
}
