using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Projects;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Resolves provider and project defaults and keeps reasoning choices specific to the model.
/// </summary>
public sealed class ModelPicker : ObservableObject
{
    internal ModelPicker(Project? defaults, string model, string effort, bool profile = false)
    {
        _profile = profile;
        _defaults = defaults;
        _model = new Choice(model, model);
        _effort = new Choice(effort, effort);
        Populate([]);
    }

    internal void Populate(IReadOnlyList<AgentModel> models)
    {
        _catalog = models;
        var inherited = InheritedModel();
        var label = string.IsNullOrEmpty(_defaults?.Model) ? "Codex default" : "Project";
        var name = inherited?.Label ?? _defaults?.Model;
        var choices = models.Select(m => new Choice(m.Id, m.Label)).ToList();
        choices.Insert(0, new Choice("", string.IsNullOrEmpty(name) ? label : $"{label} · {name}"));
        if (_profile) choices[0] = new Choice("", "Use task setting");
        _model = Restore(choices, _model.Value);
        Models = choices;
        OnPropertyChanged(nameof(Models));
        OnPropertyChanged(nameof(Model));
        UpdateEfforts(true);
    }

    private AgentModel? InheritedModel() => string.IsNullOrEmpty(_defaults?.Model)
        ? _catalog.FirstOrDefault(m => m.IsDefault) : _catalog.FirstOrDefault(m => m.Id == _defaults.Model);

    private void UpdateEfforts(bool preserve)
    {
        var model = _model.Value == "" ? InheritedModel() : _catalog.FirstOrDefault(m => m.Id == _model.Value);
        var choices = model?.Efforts.Select(e => new Choice(e, Format(e))).ToList() ?? [];
        var inherited = _defaults?.Effort ?? "";
        var compatible = inherited == "" || model == null || choices.Any(c => c.Value == inherited);
        if (compatible)
        {
            var label = inherited != "" ? $"Project · {Format(inherited)}" : "Codex default";
            if (inherited == "" && !string.IsNullOrEmpty(model?.DefaultEffort))
                label += $" · {Format(model.DefaultEffort)}";
            choices.Insert(0, new Choice("", label));
        }
        if (choices.Count == 0) choices.Add(new Choice("", "Codex default"));
        if (_profile) choices[0] = new Choice("", "Use task setting");
        var selected = choices.FirstOrDefault(c => c.Value == _effort.Value);
        if (selected == null && preserve && _effort.Value != "")
            selected = Restore(choices, _effort.Value);
        _effort = selected ?? choices.FirstOrDefault(c => c.Value == model?.DefaultEffort) ?? choices[0];
        Efforts = choices;
        OnPropertyChanged(nameof(Efforts));
        OnPropertyChanged(nameof(Effort));
    }

    private static Choice Restore(List<Choice> choices, string value)
    {
        var existing = choices.FirstOrDefault(c => c.Value == value);
        if (existing != null) return existing;
        var saved = new Choice(value, $"{value} (saved)");
        choices.Add(saved);
        return saved;
    }

    private static string Format(string value) => value switch
    {
        "xhigh" => "Extra high",
        "" => "",
        _ => char.ToUpperInvariant(value[0]) + value[1..]
    };

    public IReadOnlyList<Choice> Models { get; private set; } = [];
    public IReadOnlyList<Choice> Efforts { get; private set; } = [];

    public Choice Model
    {
        get => _model;
        set
        {
            if (value != null && Models.Contains(value) && SetProperty(ref _model, value))
                UpdateEfforts(false);
        }
    }

    public Choice Effort
    {
        get => _effort;
        set
        {
            if (value != null && Efforts.Contains(value)) SetProperty(ref _effort, value);
        }
    }

    private readonly bool _profile;
    private readonly Project? _defaults;
    private IReadOnlyList<AgentModel> _catalog = [];
    private Choice _model;
    private Choice _effort;
}
