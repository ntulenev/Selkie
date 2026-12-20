using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Presentation;

/// <summary>
/// Local editor drafts, named templates and preferences separate from the execution queue.
/// </summary>
public sealed class WorkspaceData
{
    public Dictionary<Guid, string> Scenarios { get; set; } = [];
    public List<PrototypeKit> Starters { get; set; } = [];
    public Dictionary<Guid, List<LaunchProfile>> Launches { get; set; } = [];
    public Dictionary<string, DevelopmentStandards> Standards { get; set; } = [];
    public List<Workflow> VisualWorkflows { get; set; } = GraphTemplates.Create();
    public AgentLibrary Agents { get; set; } = AgentLibrary.Defaults();
    public Dictionary<string, TaskPreset> Drafts { get; set; } = [];
    public Dictionary<string, TaskPreset> Templates { get; set; } = [];
    public string DefaultModel { get; set; } = "";
    public string DefaultEffort { get; set; } = "";
    public HashSet<Guid> Archived { get; set; } = [];
    public Dictionary<Guid, string> Screenshots { get; set; } = [];
    public double SidebarWidth { get; set; } = 212;
    public double InspectorHeight { get; set; } = 306;
    public double DetailsShare { get; set; } = 11d / 21;
    public bool LogPinned { get; set; }
    public bool SidebarHidden { get; set; }
    public List<ReviewNote> ReviewNotes { get; set; } = [];
    public string EditorPath { get; set; } = "";
    public Guid? LastProject { get; set; }
    public bool Light { get; set; }
    public bool ShowStats { get; set; } = true;
    public bool LargeText { get; set; }
    public bool Notifications { get; set; } = true;
    public bool AutomaticUpdates { get; set; }
    public int RetentionDays { get; set; }
    public bool Chime { get; set; }
    public bool MinimizeToTray { get; set; }
}
