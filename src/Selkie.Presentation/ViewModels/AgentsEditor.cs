using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Edits reusable roles and workflows in isolation until the whole library validates and saves.
/// </summary>
public sealed partial class AgentsEditor : ObservableObject
{
    internal AgentsEditor(IWorkspaceLibrary library, IModelCatalog catalog, IReadOnlyList<AgentModel> models)
    {
        _library = library;
        _catalog = catalog;
        _models = models;
        var agents = library.Data.Agents;
        Profiles = new(agents.Profiles.Select(p => new ProfileDraft(p)));
        Options = new([FlowDraft.Skip, .. Profiles]);
        Flows = new(agents.Workflows.Select(w => new FlowDraft(w, Profiles)));
        Profile = Flows.First().Developer;
        Flow = Flows.First();
        foreach (var draft in Profiles) draft.Picker.Populate(models);
    }

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken token)
    {
        Status = "Loading models…";
        try
        {
            _models = await _catalog.ListAsync(token);
            foreach (var profile in Profiles) profile.Picker.Populate(_models);
            Status = "Models available through Codex";
        }
        catch (Exception) { Status = "Models unavailable · retry or use saved settings"; }
    }

    [RelayCommand]
    private void CopyProfile()
    {
        var copy = new ProfileDraft(Profile.Snapshot() with { Name = Profile.Label + " copy" });
        copy.Picker.Populate(_models);
        Profiles.Add(copy);
        Options.Add(copy);
        Profile = copy;
        Error = "";
    }

    [RelayCommand]
    private void RemoveProfile()
    {
        if (Flows.FirstOrDefault(w => w.Uses(Profile)) is { } used)
        {
            Error = $"Replace this profile in {used.Label} before removing it.";
            return;
        }
        var previous = Profile;
        Profile = Profiles.First(p => p != previous);
        Profiles.Remove(previous);
        Options.Remove(previous);
        Error = "";
    }

    [RelayCommand]
    private void CopyFlow()
    {
        try
        {
            var agents = Snapshot();
            var source = agents.Workflows[Flows.IndexOf(Flow)];
            var copy = new FlowDraft(source with { Name = source.Name + " copy" }, Profiles);
            Flows.Add(copy);
            Flow = copy;
            Error = "";
        }
        catch (ArgumentException error) { Error = error.Message; }
    }

    [RelayCommand]
    private void RemoveFlow()
    {
        if (Flows.Count == 1)
        {
            Error = "Keep at least one workflow.";
            return;
        }
        var previous = Flow;
        Flow = Flows.First(w => w != previous);
        Flows.Remove(previous);
        Error = "";
    }

    private AgentLibrary Snapshot()
    {
        var result = new AgentLibrary
        {
            Profiles = Profiles.Select(p => p.Snapshot()).ToArray(),
            Workflows = Flows.Select(w => w.Snapshot()).ToArray()
        };
        result.Validate();
        return result;
    }

    /// <summary>
    /// Commits validated settings atomically, retaining the previous library if writing fails.
    /// </summary>
    public async Task<bool> SaveAsync()
    {
        var previous = _library.Data.Agents;
        try
        {
            _library.Data.Agents = Snapshot();
            await _library.SaveAsync();
            return true;
        }
        catch (Exception error)
        {
            _library.Data.Agents = previous;
            Error = error.Message;
            return false;
        }
    }

    public ObservableCollection<ProfileDraft> Profiles { get; }
    public ObservableCollection<ProfileDraft> Options { get; }
    public ObservableCollection<FlowDraft> Flows { get; }
    [ObservableProperty] public partial ProfileDraft Profile { get; set; }
    [ObservableProperty] public partial FlowDraft Flow { get; set; }
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string Error { get; set; } = "";

    private readonly IWorkspaceLibrary _library;
    private readonly IModelCatalog _catalog;
    private IReadOnlyList<AgentModel> _models;
}
