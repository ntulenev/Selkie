using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Presentation;

/// <summary>
/// Local editor drafts, named templates and preferences separate from the execution queue.
/// </summary>
public sealed class WorkspaceData
{
    /// <summary>
    /// Checks persisted collections and nested records without reading files or running commands.
    /// </summary>
    public void Validate()
    {
        if (LaunchHistory == null || LaunchHistory.Count > LaunchCapacity ||
            LaunchHistory.Any(row => row == null || string.IsNullOrWhiteSpace(row.Name) ||
                string.IsNullOrWhiteSpace(row.Root) || row.Started == default))
            throw new ArgumentException("Invalid prototype launch history.");
        if (RecentCommands == null || RecentTasks == null || RecentCommands.Count > HistoryCapacity ||
            RecentTasks.Count > HistoryCapacity || RecentCommands.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Invalid recent command or task history.");
        ArgumentNullException.ThrowIfNull(RecentProjects);
        ArgumentNullException.ThrowIfNull(LastTasks);
        ArgumentNullException.ThrowIfNull(QuickKeys);
        if (Blueprints == null || Blueprints.Values.Any(s => s == null))
            throw new ArgumentException("Missing project template.");
        ArgumentNullException.ThrowIfNull(Blueprints);
        foreach (var setup in Blueprints.Values) setup.Validate();
        ArgumentNullException.ThrowIfNull(Machine);
        if (Library == null || Library.Count > LibraryCapacity || Library.Any(p =>
            string.IsNullOrWhiteSpace(p.Key) || p.Key.Length > TitleLimit ||
            string.IsNullOrWhiteSpace(p.Value) || p.Value.Length > NoteLimit))
            throw new ArgumentException("Store up to 200 notes, each with a short name and up to 8,000 characters.");
        if (Layouts == null || Layouts.Values.Any(p => p == null || !double.IsFinite(p.Sidebar) ||
            !double.IsFinite(p.Height) || !double.IsFinite(p.Split) || p.Split is <= 0 or >= 1))
            throw new ArgumentException("Invalid workspace layout.");
        Machine.Validate();
        if (Drafts == null || Templates == null || Archived == null || Archived.Any(id => id == null) || Agents == null ||
            Screenshots == null || ReviewNotes == null || ReviewNotes.Any(n => n is not { IsValid: true }) ||
            Screenshots.Any(pair => string.IsNullOrWhiteSpace(pair.Value)) ||
            Scenarios == null || Scenarios.Values.Any(s => s == null) ||
            Starters == null || Starters.Any(s => string.IsNullOrWhiteSpace(s?.Label)) ||
            Launches == null || Launches.Values.Any(list => list == null ||
                list.Any(p => string.IsNullOrWhiteSpace(p?.Name) || string.IsNullOrWhiteSpace(p.Command))))
            throw new ArgumentException("Invalid workspace state.");
        if (!double.IsFinite(SidebarWidth) || !double.IsFinite(InspectorHeight) ||
            !double.IsFinite(DetailsShare) || RetentionDays < 0 || BackupCount is < 0 or > MaximumBackups)
            throw new ArgumentException("Invalid workspace preferences.");
        if (Standards == null || Standards.Values.Any(s => s == null))
            throw new ArgumentException("Invalid development standards.");
        foreach (var standard in Standards.Values) standard.Validate();
        if (Requests == null || Requests.Values.Any(list => list == null || list.Any(r => r == null)))
            throw new ArgumentException("Invalid saved requests.");
        foreach (var request in Requests.Values.SelectMany(list => list)) request.Validate();
        Agents.Validate();
        if (VisualWorkflows == null || VisualWorkflows.Any(w => w?.Graph == null))
            throw new ArgumentException("Invalid graph library.");
        foreach (var graph in VisualWorkflows) graph.Validate();
        if (ReviewDrafts == null) throw new ArgumentException("Missing feedback drafts.");
        foreach (var (id, draft) in ReviewDrafts)
        {
            if (id == Guid.Empty || draft?.Text == null || draft.Attempt <= 0 || draft.Files.IsDefault)
                throw new ArgumentException("Invalid feedback draft.");
            TaskAttachment.ValidateSet(draft.Files, imagesOnly: true);
        }
        foreach (var preset in Drafts.Values.Concat(Templates.Values))
        {
            if (preset?.Files == null ||
                preset.Dependencies?.Any(id => id == null) == true ||
                preset.Title == null || preset.Description == null || preset.Instructions == null ||
                preset.Model == null || preset.Effort == null || !Enum.IsDefined(preset.Priority))
                throw new ArgumentException("Invalid task preset.");
            TaskAttachment.ValidateSet(preset.Files);
            preset.Workflow?.Validate();
        }
    }

    /// <summary>
    /// Applies just the fields owned by the app settings editor.
    /// </summary>
    /// <param name="proposed">
    /// Saved default choices.
    /// </param>
    public void ApplyDefaults(WorkspaceData proposed)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        DefaultModel = proposed.DefaultModel;
        DefaultEffort = proposed.DefaultEffort;
        LargeText = proposed.LargeText;
        Notifications = proposed.Notifications;
        MinimizeToTray = proposed.MinimizeToTray;
        Chime = proposed.Chime;
        AutomaticUpdates = proposed.AutomaticUpdates;
    }

    /// <summary>
    /// Copies mutable collections on their owning thread before background serialization.
    /// Collection elements are immutable snapshots.
    /// </summary>
    public WorkspaceData Snapshot()
    {
        var copy = (WorkspaceData)MemberwiseClone();
        copy.Requests = Requests.ToDictionary(pair => pair.Key, pair => pair.Value.ToList());
        copy.Scenarios = new(Scenarios);
        copy.Starters = new(Starters);
        copy.Launches = Launches.ToDictionary(pair => pair.Key, pair => pair.Value.ToList());
        copy.RecentTasks = new(RecentTasks);
        copy.RecentCommands = new(RecentCommands);
        copy.RecentProjects = new(RecentProjects);
        copy.LastTasks = new(LastTasks);
        copy.QuickKeys = new(QuickKeys);
        copy.Blueprints = new(Blueprints);
        copy.Standards = new(Standards);
        copy.VisualWorkflows = new(VisualWorkflows);
        copy.ReviewDrafts = new(ReviewDrafts);
        copy.Drafts = new(Drafts);
        copy.Templates = new(Templates);
        copy.Archived = new(Archived);
        copy.Screenshots = new(Screenshots);
        copy.ReviewNotes = new(ReviewNotes);
        copy.LaunchHistory = new(LaunchHistory);
        copy.Library = new(Library);
        copy.Layouts = new(Layouts);
        return copy;
    }

    public Dictionary<ProjectId, List<SavedRequest>> Requests { get; set; } = [];
    public Dictionary<ProjectId, string> Scenarios { get; set; } = [];
    public List<PrototypeKit> Starters { get; set; } = [];
    public Dictionary<ProjectId, List<LaunchProfile>> Launches { get; set; } = [];
    public List<Guid> RecentTasks { get; set; } = [];
    public List<string> RecentCommands { get; set; } = [];
    internal const int HistoryCapacity = 12;
    public List<Guid> RecentProjects { get; set; } = [];
    public Dictionary<Guid, Guid> LastTasks { get; set; } = [];
    public Dictionary<string, string> QuickKeys { get; set; } = [];
    public Dictionary<string, ProjectSetup> Blueprints { get; set; } = [];
    public Dictionary<string, DevelopmentStandards> Standards { get; set; } = [];
    public List<Workflow> VisualWorkflows { get; set; } = GraphTemplates.Create();
    public AgentLibrary Agents { get; set; } = AgentLibrary.Defaults();
    public Dictionary<Guid, ReviewDraft> ReviewDrafts { get; set; } = [];
    public Dictionary<string, TaskPreset> Drafts { get; set; } = [];
    public Dictionary<string, TaskPreset> Templates { get; set; } = [];
    public string DefaultModel { get; set; } = "";
    public string DefaultEffort { get; set; } = "";
    public HashSet<WorkItemId> Archived { get; set; } = [];
    public Dictionary<Guid, string> Screenshots { get; set; } = [];
    public double SidebarWidth { get; set; } = 212;
    public double InspectorHeight { get; set; } = 306;
    public double DetailsShare { get; set; } = 11d / 21;
    public bool LogPinned { get; set; }
    public bool SidebarHidden { get; set; }
    public List<ReviewNote> ReviewNotes { get; set; } = [];
    public string EditorPath { get; set; } = "";
    public ProjectId? LastProject { get; set; }
    public bool Light { get; set; }
    public bool ShowStats { get; set; } = true;
    public List<LaunchEntry> LaunchHistory { get; set; } = [];
    public bool FocusStudio { get; set; }
    public bool LargeText { get; set; }
    public bool Notifications { get; set; } = true;
    public bool AutomaticUpdates { get; set; }
    public const int MaximumBackups = 30;
    public Dictionary<string, string> Library { get; set; } = [];
    public const int LaunchCapacity = 200;
    private const int LibraryCapacity = 200;
    private const int TitleLimit = 100;
    private const int NoteLimit = 8000;
    public Dictionary<string, PaneLayout> Layouts { get; set; } = [];
    public MachineLimits Machine { get; set; } = new();
    public int BackupCount { get; set; }
    public int RetentionDays { get; set; }
    public bool Chime { get; set; }
    public bool MinimizeToTray { get; set; }
}
