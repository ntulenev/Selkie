using System.Windows;
using System.Windows.Controls;
using Selkie.Models.Projects;

namespace Selkie.App.Views;

/// <summary>
/// Separates local preparation, explicit publication and GitHub draft creation.
/// </summary>
public partial class ProjectTools
{
    private async void ReleaseAction(object sender, RoutedEventArgs e)
    {
        if (_candidate == null) { ReleaseStatus.Text = "Preview a release first."; return; }
        var plan = _candidate;
        var operation = Enum.Parse<RepositoryOperation>((string)((Button)sender).Tag);
        var request = new RepositoryRequest { Head = plan.Revision, Branch = plan.Branch,
            Operation = operation, Tag = plan.Tag };
        try
        {
            Actions.IsEnabled = false;
            var remote = operation is RepositoryOperation.PushRelease or RepositoryOperation.DraftRelease;
            if (remote)
            {
                ReleaseWork.Busy = true;
                ReleaseStatus.Text = "Checking release destination…";
                var destination = await _board.RepositoryAsync(_project,
                    request with { Operation = RepositoryOperation.InspectTag }, _lifetime.Token);
                request = request with { Destination = destination };
                ReleaseWork.Busy = false;
                ReleaseStatus.Text = destination;
            }
            var detail = operation switch
            {
                RepositoryOperation.PushRelease => $"Push branch and annotated tag to {request.Destination}?",
                RepositoryOperation.DraftRelease => $"Create a GitHub draft with generated notes on {request.Destination}?",
                RepositoryOperation.ReleaseBranch => $"Create local branch release/{plan.Tag}?",
                _ => "Run all profile builds, tests and configured checks on this trusted checkout?"
            };
            if (Dialogs.Confirm(this, $"{detail}\n\n{plan.Branch} · {plan.Tag}\n{plan.Revision}",
                "Review release action", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                != MessageBoxResult.Yes) return;
            ReleaseWork.Busy = true;
            ReleaseStatus.Text = operation switch
            {
                RepositoryOperation.PushRelease => "Pushing branch and tag…",
                RepositoryOperation.DraftRelease => "Creating release draft…",
                RepositoryOperation.ReleaseBranch => "Creating local release branch…",
                _ => "Running release checks…"
            };
            ReleaseStatus.Text = await _board.RepositoryAsync(_project, request, _lifetime.Token);
        }
        catch (Exception ex) { ReleaseStatus.Text = ex.GetBaseException().Message; }
        finally { ReleaseWork.Busy = false; Actions.IsEnabled = true; }
    }

    private async void LoadTag(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = await _board.RepositoryAsync(_project, new(), _lifetime.Token);
            var pair = text.Split('\n')[0].Split(' ', 2);
            var tag = ExistingTag.Text.Trim();
            ResetPreview();
            _candidate = new ReleasePlan(_project.Id, pair[1], pair[0], "", tag, "");
            ReleaseText.Text = $"Selected {tag} · {pair[1]} · {pair[0]}";
            ReleaseStatus.Text = "Publication verifies the annotated tag and GitHub destination before confirmation.";
        }
        catch (Exception ex) { ReleaseStatus.Text = ex.Message; }
    }

    private ReleasePlan? _candidate;
}
