using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Selkie.Models.Board;

namespace Selkie.Presentation.ViewModels;

/// <summary>
/// Binds answers and one-time decisions to the exact prompt shown on the dashboard.
/// </summary>
public sealed partial class AttentionRequest : ObservableObject
{
    internal AttentionRequest(TaskAlert alert, Action<WorkItem, Func<HumanReply>> respond)
    {
        Alert = alert;
        _respond = respond;
    }

    [RelayCommand]
    private void Send() => _respond(Alert.Item, () => HumanReply.Answer(Answer));

    [RelayCommand]
    private void Approve() => _respond(Alert.Item, () => HumanReply.Decide(true));

    [RelayCommand]
    private void Decline() => _respond(Alert.Item, () => HumanReply.Decide(false));

    public TaskAlert Alert { get; }
    public bool Question => Alert.Item.Block == Block.Question;
    public bool Approval => Alert.Item.Block == Block.Approval;
    public bool Blocked => Alert.Item.Stage == Stage.Blocked;
    public string Color => Alert.Item.AwaitingInput ? "#FFCDAB" : Blocked ? "#FF9696" : "#C8AAFF";
    [ObservableProperty] public partial string Answer { get; set; } = "";
    private readonly Action<WorkItem, Func<HumanReply>> _respond;
}
