using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Workflows;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// An ordered workflow whose optional slots can point to the editor's skip option.
/// </summary>
public sealed partial class FlowDraft : ObservableObject
{
    internal FlowDraft(Workflow flow, IReadOnlyList<ProfileDraft> profiles)
    {
        ProfileDraft Resolve(AgentProfile? role) =>
            role == null ? Skip : profiles.Single(p => p.Label.Trim() == role.Name);
        Label = flow.Name;
        Architect = Resolve(flow.Architect);
        Developer = Resolve(flow.Developer);
        Reviewer = Resolve(flow.Reviewer);
        Quality = Resolve(flow.Quality);
        Documentation = Resolve(flow.Documentation);
        Release = Resolve(flow.Release);
        ApprovePlan = flow.ApprovePlan;
        Retries = flow.Retries.ToString();
        Turns = flow.Turns.ToString();
        Minutes = flow.Minutes.ToString();
    }

    internal bool Uses(ProfileDraft profile) =>
        new[] { Architect, Developer, Documentation, Reviewer, Quality, Release }.Contains(profile);

    internal Workflow Snapshot()
    {
        static AgentProfile? Optional(ProfileDraft profile) => profile == Skip ? null : profile.Snapshot();
        if (!int.TryParse(Retries, out var retries) || !int.TryParse(Turns, out var turns) ||
            !int.TryParse(Minutes, out var minutes)) throw new ArgumentException("Enter whole numbers for limits.");
        var flow = new Workflow
        {
            Name = Label.Trim(), Developer = Developer.Snapshot(), Architect = Optional(Architect),
            Reviewer = Optional(Reviewer), Documentation = Optional(Documentation), Release = Optional(Release),
            Quality = Optional(Quality), ApprovePlan = ApprovePlan && Architect != Skip,
            Retries = retries, Turns = turns, Minutes = minutes
        };
        flow.Validate();
        return flow;
    }

    [ObservableProperty] public partial string Label { get; set; }
    public bool HasPlan => Architect != Skip;
    [NotifyPropertyChangedFor(nameof(HasPlan))]
    [ObservableProperty] public partial ProfileDraft Architect { get; set; }
    [ObservableProperty] public partial ProfileDraft Developer { get; set; }
    [ObservableProperty] public partial ProfileDraft Documentation { get; set; }
    [ObservableProperty] public partial ProfileDraft Reviewer { get; set; }
    [ObservableProperty] public partial ProfileDraft Quality { get; set; }
    [ObservableProperty] public partial ProfileDraft Release { get; set; }
    [ObservableProperty] public partial bool ApprovePlan { get; set; }
    [ObservableProperty] public partial string Retries { get; set; }
    [ObservableProperty] public partial string Turns { get; set; }
    [ObservableProperty] public partial string Minutes { get; set; }
    internal static ProfileDraft Skip { get; } = new(new AgentProfile { Name = "Skip", Instructions = "" });
}
