using CommunityToolkit.Mvvm.ComponentModel;
using Selkie.Models.Workflows;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Editable copy of a profile shared across the workflow drafts in one editor.
/// </summary>
public sealed partial class ProfileDraft : ObservableObject
{
    internal ProfileDraft(AgentProfile profile)
    {
        Label = profile.Name;
        Instructions = profile.Instructions;
        Skills = profile.Skills;
        Access = profile.Access.ToString();
        Picker = new ModelPicker(null, profile.Model, profile.Effort, profile: true);
    }

    internal AgentProfile Snapshot() => new()
    {
        Name = Label.Trim(), Instructions = Instructions.Trim(), Skills = Skills.Trim(),
        Access = Enum.Parse<ProfileAccess>(Access),
        Model = Picker.Model.Value, Effort = Picker.Effort.Value
    };

    [ObservableProperty] public partial string Label { get; set; }
    [ObservableProperty] public partial string Instructions { get; set; }
    [ObservableProperty] public partial string Skills { get; set; }
    [ObservableProperty] public partial string Access { get; set; }
    public ModelPicker Picker { get; }
    public Choice[] Permissions { get; } =
    [
        new(nameof(ProfileAccess.ReadOnly), "Read only"),
        new(nameof(ProfileAccess.Workspace), "Workspace · ask for approval"),
        new(nameof(ProfileAccess.Task), "Workspace · allow task full access")
    ];
}
