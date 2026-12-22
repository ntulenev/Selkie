using System.Security.Cryptography;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Models.Workflows;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Isolated editable draft. Saving validates values before changing the board.
/// </summary>
public sealed partial class BoardEditor : ObservableObject
{
    internal BoardEditor(EditorMode mode, Project? project, WorkItem? selected, WorkspaceData data)
    {
        _taskPolicy = project?.Policy ?? new ExecutionPolicy();
        EditingProject = mode is EditorMode.Add or EditorMode.Settings;
        AddingProject = mode == EditorMode.Add;
        IsDefaults = mode == EditorMode.Defaults;
        EditingTask = !EditingProject && !IsDefaults;
        LargeText = data.LargeText;
        Notifications = data.Notifications;
        MinimizeToTray = data.MinimizeToTray;
        Chime = data.Chime;
        AutomaticUpdates = data.AutomaticUpdates;
        _draftProject = mode == EditorMode.Settings ? project : null;
        _draftTask = mode == EditorMode.Edit ? selected : null;
        if (_draftTask != null) _originalVersion = EditableVersion(_draftTask);
        Heading = mode switch
        {
            EditorMode.Settings => "Project settings", EditorMode.Add => "New project",
            EditorMode.Edit => "Edit task", EditorMode.Duplicate => "Duplicate task", EditorMode.Defaults => "App settings", _ => "New task"
        };
        Label = EditingProject ? "Project name" : "Task title";
        Title = _draftProject?.Name ?? _draftTask?.Title ?? "";
        Description = _draftTask?.Description ?? "";
        Path = _draftProject?.Path.Value ?? "";
        Limit = (_draftProject?.MaxConcurrency ?? 1).ToString();
        Picker = new ModelPicker(EditingTask ? project : null, _draftProject?.Model ?? _draftTask?.Model ?? "",
            _draftProject?.Effort ?? _draftTask?.Effort ?? "");
        Instructions = _draftProject?.Instructions ?? _draftTask?.Instructions ?? "";
        Priority = _draftTask?.Priority ?? Priority.Normal;
        Workflows = new(WorkflowChoice.From(data));
        _workflow = Workflows.First();
        SelectWorkflow(mode switch
        {
            EditorMode.Duplicate => selected?.Workflow,
            EditorMode.New or EditorMode.Settings => project?.Policy.DefaultWorkflow,
            _ => _draftTask?.Workflow
        });
        FullAccess = _draftTask?.FullAccess ?? false;
        if (_draftTask != null)
            foreach (var file in _draftTask.Attachments) Attachments.Add(file);
        var policy = _draftProject?.Policy ?? new ExecutionPolicy();
        Languages = policy.Languages;
        ApplyStandards(policy.Standards);
        AutoCommit = policy.AutoCommit;
        FastForwardOnly = policy.FastForwardOnly;
        TargetBranch = policy.TargetBranch;
        Memory = policy.Memory;
        IncludeMap = policy.IncludeMap;
        AccessIndex = (int)policy.Access;
        IdleLimit = policy.IdleLimit;
        RequireTests = policy.RequireTests;
        DelegateReviews = policy.DelegateReviews;
        RouteModels = policy.RouteModels;
        IncludeSymbols = policy.IncludeSymbols;
        LearnCorrections = policy.LearnCorrections;
        AllowNewSource = policy.AllowNewSource;
        AutoMerge = policy.AutoMerge;
        CleanMerged = policy.CleanMerged;
        TokenBudget = policy.TokenBudget;
        SaveCheckpoints = policy.SaveCheckpoints;
        ExposeBoard = policy.ExposeBoard;
        ListMcp = policy.ListMcp;
        CheckPreset = policy.CheckPreset;
        RequireSandbox = policy.RequireSandbox;
        Corrections = policy.Corrections;
        VerifyBuild = _draftProject?.VerifyBuild ?? false;
        VerifyTests = _draftProject?.VerifyTests ?? false;
        ReviewWithCodex = _draftProject?.ReviewWithCodex ?? false;
        BranchPattern = _draftProject?.BranchPattern ?? BranchTemplate.Default;
        UseWorktrees = _draftProject?.UseWorktrees ?? false;
        WaitForReview = _draftProject?.WaitForReview ?? false;
        if (mode == EditorMode.Add || IsDefaults) Picker = new ModelPicker(null, data.DefaultModel, data.DefaultEffort);
        if (mode == EditorMode.Duplicate && selected != null)
        {
            Title = selected.Title + " (copy)";
            Description = selected.Description;
            Priority = selected.Priority;
            Instructions = selected.Instructions;
            Picker = new ModelPicker(project, selected.Model, selected.Effort);
        }
    }

    partial void OnSourceChanged(string oldValue, string newValue)
    {
        if (oldValue == EXISTING || newValue == EXISTING) Path = "";
        Error = "";
        OnPropertyChanged(nameof(Creating));
        OnPropertyChanged(nameof(FromIdea));
        OnPropertyChanged(nameof(FolderLabel));
        OnPropertyChanged(nameof(Destination));
        OnPropertyChanged(nameof(SaveLabel));
    }

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(Destination));

    partial void OnPathChanged(string value) => OnPropertyChanged(nameof(Destination));

    internal DevelopmentStandards Standards()
    {
        var result = new DevelopmentStandards
        {
            Stack = Stack.Trim(), Guidelines = Guidelines.Trim(), Skills = Skills.Trim()
        };
        result.Validate();
        return result;
    }

    internal void ApplyStandards(DevelopmentStandards standards)
    {
        Stack = standards.Stack;
        Guidelines = standards.Guidelines;
        Skills = standards.Skills;
    }

    internal WorkItem? OriginalTask => _draftTask;
    internal Project? OriginalProject => _draftProject;

    internal Project ProjectDraft()
    {
        if (!int.TryParse(Limit, out var max)) throw new ArgumentException("Enter a numeric limit.");
        if (Creating && Starter is { } starter)
        {
            var profile = starter.Profile();
            if (Languages.Main.Folder != "." || Languages.Main.Language != profile.Language ||
                Languages.Main.Preset != profile.Preset)
                throw new ArgumentException("Reapply a matching starter or clear setup before changing the main profile.");
        }
        var root = Creating ? RepositoryPath.NewChild(Path, Title) : new RepositoryPath(Path);
        return (_draftProject ?? new Project(Title, root)) with
        {
            Policy = (_draftProject?.Policy ?? new ExecutionPolicy()) with
            {
                Starter = Creating ? Starter : _draftProject?.Policy.Starter,
                Languages = Languages, Standards = Standards(), DefaultWorkflow = Workflow.Plan,
                AutoCommit = AutoCommit, FastForwardOnly = FastForwardOnly, TargetBranch = TargetBranch.Trim(),
                Memory = Memory.Trim(), IncludeMap = IncludeMap,
                IdleLimit = IdleLimit,
                RequireTests = RequireTests,
                DelegateReviews = DelegateReviews,
                RouteModels = RouteModels,
                IncludeSymbols = IncludeSymbols,
                LearnCorrections = LearnCorrections,
                AllowNewSource = AllowNewSource,
                AutoMerge = AutoMerge,
                CleanMerged = CleanMerged,
                TokenBudget = TokenBudget,
                SaveCheckpoints = SaveCheckpoints,
                ExposeBoard = ExposeBoard,
                ListMcp = ListMcp,
                CheckPreset = CheckPreset,
                Access = (ProfileAccess)AccessIndex, RequireSandbox = RequireSandbox, Corrections = Corrections
            },
            BranchPattern = BranchPattern.Trim(),
            Name = Title, Path = root, MaxConcurrency = max, UseWorktrees = UseWorktrees, Model = Picker.Model.Value,
            VerifyBuild = VerifyBuild, VerifyTests = VerifyTests, ReviewWithCodex = ReviewWithCodex,
            Effort = Picker.Effort.Value, Instructions = Instructions, WaitForReview = WaitForReview
        };
    }

    internal WorkItem TaskDraft(ProjectId project)
    {
        if (HasDraftConflict && !ConfirmReplacement)
            throw new InvalidOperationException("Review the current task before replacing its saved values.");
        if (HasMissingPrerequisites) throw new InvalidOperationException(MISSING_PREREQUISITES);
        return (_draftTask ?? new WorkItem(project, Title)).Edit(Title, Description, Priority,
            Picker.Model.Value, Picker.Effort.Value, Instructions)
            .WithFullAccess(FullAccess).WithWorkflow(Workflow.Plan)
            .WithAttachments(Attachments).WithDependencies(RequiredIds());
    }

    private void SelectWorkflow(Workflow? plan)
    {
        var option = Workflows.FirstOrDefault(w => w.Plan == plan);
        if (option == null)
        {
            option = new WorkflowChoice($"{plan!.Name} (saved)", plan);
            Workflows.Add(option);
        }
        Workflow = option;
    }

    public System.Collections.ObjectModel.ObservableCollection<WorkflowChoice> Workflows { get; }

    public WorkflowChoice Workflow
    {
        get => _workflow;
        set
        {
            if (value == null || !SetProperty(ref _workflow, value)) return;
            FullAccess = false;
            OnPropertyChanged(nameof(CanChangeAccess));
            OnPropertyChanged(nameof(AccessHelp));
        }
    }

    private WorkItemId[] RequiredIds() =>
        Candidates.Where(p => p.Required).Select(p => p.Item.Id).Concat(_missingPrerequisites).ToArray();

    public bool HasMissingPrerequisites => _missingPrerequisites.Length > 0;

    [RelayCommand]
    private void RemoveMissingPrerequisites()
    {
        _missingPrerequisites = [];
        OnPropertyChanged(nameof(HasMissingPrerequisites));
        if (Error == MISSING_PREREQUISITES) Error = "";
    }

    public Prerequisite[] Candidates { get; internal set; } = [];

    private static string EditableVersion(WorkItem task)
    {
        var fields = JsonSerializer.SerializeToUtf8Bytes(new
        {
            task.Title, task.Description, task.Instructions, task.Priority, task.Model, task.Effort,
            task.Attachments, task.Dependencies, task.Workflow, task.FullAccess
        });
        return Convert.ToHexString(SHA256.HashData(fields));
    }

    internal void RestoreDraft(TaskPreset preset, Project? project, IReadOnlyList<AgentModel> models)
    {
        if (_draftTask != null && _originalVersion != preset.OriginalVersion)
        {
            HasDraftConflict = true;
            // Keep the stale baseline across autosaves and restarts until the user actually saves.
            _originalVersion = preset.OriginalVersion;
        }
        Restore(preset, project, models);
    }

    public bool HasDraftConflict { get; private set; }
    public string CurrentTaskSummary => $"{_draftTask?.Title} · {_draftTask?.Priority}";
    public string? CurrentDescription => _draftTask?.Description;
    [ObservableProperty] public partial bool ConfirmReplacement { get; set; }

    internal TaskPreset Snapshot(bool template = false) => new(Title, Description, Instructions, Priority,
        Picker.Model.Value, Picker.Effort.Value, template ? [] : Attachments.ToArray(),
        template ? null : RequiredIds(), Workflow.Plan)
    {
        OriginalVersion = template ? null : _originalVersion,
        RevokeFullAccess = !template && _draftTask?.FullAccess == true && !FullAccess
    };

    internal void Restore(TaskPreset preset, Project? project, IReadOnlyList<AgentModel> models)
    {
        if (preset.Dependencies != null)
        {
            _missingPrerequisites = preset.Dependencies.Except(Candidates.Select(p => p.Item.Id)).ToArray();
            OnPropertyChanged(nameof(HasMissingPrerequisites));
            foreach (var option in Candidates) option.Required = preset.Dependencies.Contains(option.Item.Id);
        }
        SelectWorkflow(preset.Workflow);
        if (preset.RevokeFullAccess) FullAccess = false;
        Title = preset.Title;
        Description = preset.Description;
        Instructions = preset.Instructions;
        Priority = preset.Priority;
        Attachments.Clear();
        foreach (var file in preset.Files) Attachments.Add(file);
        Picker = new ModelPicker(project, preset.Model, preset.Effort);
        Picker.Populate(models);
    }

    [ObservableProperty] public partial bool QuickTask { get; set; }
    [ObservableProperty] public partial string DraftStatus { get; set; } = "";
    [ObservableProperty] public partial string TemplateName { get; set; } = "";
    [ObservableProperty] public partial string[] Templates { get; set; } = [];
    [ObservableProperty] public partial bool LargeText { get; set; }
    [ObservableProperty] public partial bool Notifications { get; set; }
    [ObservableProperty] public partial bool AutomaticUpdates { get; set; }
    [ObservableProperty] public partial bool Chime { get; set; }
    [ObservableProperty] public partial bool MinimizeToTray { get; set; }
    public bool IsDefaults { get; }
    public bool HasFields => !IsDefaults;
    public System.Collections.ObjectModel.ObservableCollection<TaskAttachment> Attachments { get; } = [];

    [ObservableProperty] public partial bool VerifyBuild { get; set; }
    [ObservableProperty] public partial bool VerifyTests { get; set; }
    [ObservableProperty] public partial bool ReviewWithCodex { get; set; }
    [ObservableProperty] public partial string BranchPattern { get; set; }
    [ObservableProperty] public partial bool UseWorktrees { get; set; }
    [ObservableProperty] public partial bool WaitForReview { get; set; }
    public bool WasPrivileged => _draftTask is { FullAccess: true, ThreadId: not null };
    public bool CanChangeAccess => FullAccess || _taskPolicy.FullAccessRestriction(Workflow.Plan) == null;
    public string AccessHelp => _taskPolicy.FullAccessRestriction(Workflow.Plan) ??
        "Eligible roles can run commands without approval, use the network and change files outside " +
        "this repository. Applies to retries.";
    [NotifyPropertyChangedFor(nameof(CanChangeAccess))]
    [ObservableProperty] public partial bool FullAccess { get; set; }
    [ObservableProperty] public partial string Stack { get; set; } = "";
    [ObservableProperty] public partial string Guidelines { get; set; } = "";
    [ObservableProperty] public partial string Skills { get; set; } = "";
    [ObservableProperty] public partial string PresetName { get; set; } = "";
    [ObservableProperty] public partial string[] Presets { get; set; } = [];
    public bool AddingProject { get; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StarterLabel))]
    public partial ProjectSetup? Starter { get; set; }
    public string StarterLabel => Starter?.Template ?? "Empty repository";
    public bool Creating => AddingProject && Source != EXISTING;
    public bool FromIdea => Creating && Source == IDEA;
    public string FolderLabel => Creating ? "Parent folder" : "Git repository";
    public string SaveLabel => EditingTask ? (_draftTask == null ? "Create task" : "Save changes") :
        FromIdea ? "Create and discuss" : Creating ? "Create project" : "Save";
    public string[] Sources { get; } = [EXISTING, "New repository", IDEA];
    [ObservableProperty] public partial string Source { get; set; } = EXISTING;
    [ObservableProperty] public partial string IdeaText { get; set; } = "";
    public string Destination
    {
        get
        {
            if (!Creating || string.IsNullOrWhiteSpace(Path) || string.IsNullOrWhiteSpace(Title))
                return "Choose a parent folder and a name for the new subfolder.";
            try { return RepositoryPath.NewChild(Path, Title).Value; }
            catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
            {
                return error.Message;
            }
        }
    }

    public bool EditingProject { get; }
    public bool AutoCommit { get; set; }
    public bool FastForwardOnly { get; set; }
    public string TargetBranch { get; set; }
    public string Memory { get; set; }
    public bool IncludeMap { get; set; }
    public Choice[] AccessIndexChoices { get; } =
    [
        new("0", "Read-only"),
        new("1", "Workspace with approvals"),
        new("2", "Use task settings")
    ];
    public Choice[] IdleLimitChoices { get; } =
    [
        new("0", "Off"),
        new("1", "10 minutes"),
        new("2", "30 minutes"),
        new("3", "60 minutes")
    ];
    public Choice[] CorrectionsChoices { get; } =
    [
        new("0", "Off"),
        new("1", "One additional turn"),
        new("2", "Up to two additional turns")
    ];
    public Choice[] LanguageChoices { get; } = LanguageCatalog.Presets.Select(p => p.Language)
        .Distinct().Select(name => new Choice(name, name)).ToArray();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MainLanguage))]
    [NotifyPropertyChangedFor(nameof(ToolSummary))]
    public partial LanguagePlan Languages { get; set; } = new();

    public string ToolSummary => Languages.Main.Preset +
        (Languages.Additional.IsEmpty ? "" : $" + {Languages.Additional.Length} more");

    public string MainLanguage
    {
        get => Languages.Main.Language;
        set
        {
            if (string.IsNullOrEmpty(value) || value == MainLanguage) return;
            var preset = LanguageCatalog.Presets.First(p => p.Language == value);
            Languages = Languages with { Main = preset with { Folder = Languages.Main.Folder } };
        }
    }

    public Choice[] CheckPresetChoices { get; } =
    [
        new("0", "Off"),
        new("1", "dotnet format --verify-no-changes"),
        new("2", "go test ./..."),
        new("3", "cargo test --locked"),
        new("4", "python -m unittest discover")
    ];
    public int AccessIndex { get; set; }
    public int IdleLimit { get; set; }
    public bool RequireTests { get; set; }
    public bool DelegateReviews { get; set; }
    public bool RouteModels { get; set; }
    public bool IncludeSymbols { get; set; }
    public bool LearnCorrections { get; set; }
    public bool AllowNewSource { get; set; }
    [ObservableProperty] public partial bool AutoMerge { get; set; }
    public bool CleanMerged { get; set; }
    public int TokenBudget { get; set; }
    public bool SaveCheckpoints { get; set; }
    public bool ExposeBoard { get; set; }
    public bool ListMcp { get; set; }
    public int CheckPreset { get; set; }
    public bool RequireSandbox { get; set; }
    public int Corrections { get; set; }
    public bool EditingTask { get; }
    [ObservableProperty] public partial Priority Priority { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Path { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty] public partial ModelPicker Picker { get; set; }
    [ObservableProperty] public partial string Instructions { get; set; } = "";
    [ObservableProperty] public partial string Heading { get; set; } = "";
    [ObservableProperty] public partial string Label { get; set; } = "";
    [ObservableProperty] public partial string Limit { get; set; } = "";
    [ObservableProperty] public partial string Error { get; set; } = "";
    public Priority[] Priorities { get; } = Enum.GetValues<Priority>();

    private const string EXISTING = "Open existing";
    private const string MISSING_PREREQUISITES =
        "Review and remove missing links under Prerequisite tasks before saving.";
    private const string IDEA = "From idea";
    private WorkItemId[] _missingPrerequisites = [];
    private WorkflowChoice _workflow;
    private readonly ExecutionPolicy _taskPolicy;
    private readonly Project? _draftProject;
    private string? _originalVersion;
    private readonly WorkItem? _draftTask;
}
