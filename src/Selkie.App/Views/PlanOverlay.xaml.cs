using System.Windows.Controls;

namespace Selkie.App.Views;

/// <summary>
/// Reviews proposed tasks before dispatch.
/// </summary>
public partial class PlanOverlay : UserControl
{
    /// <summary>
    /// Loads the editable proposal view.
    /// </summary>
    public PlanOverlay() => InitializeComponent();

    internal DesktopDialogs Dialogs { get; set; } = new();

    private async void Stage(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is not Presentation.ViewModels.BoardViewModel board) return;
        try
        {
            var ids = await board.StagePlanAsync();
            Dialogs.Open(new PlanMonitor(System.Windows.Window.GetWindow(this), board, ids));
        }
        catch (Exception ex) { board.PlanStatus = ex.GetBaseException().Message; }
    }

    private async void Import(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is not Presentation.ViewModels.BoardViewModel board) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Markdown|*.md;*.markdown" };
        if (!Dialogs.Pick(System.Windows.Window.GetWindow(this), dialog)) return;
        try
        {
            var file = new System.IO.FileInfo(dialog.FileName);
            if (file.Length > MAX_SPEC) throw new ArgumentException("Choose a Markdown file up to 128 KiB.");
            var prior = board.Goal;
            var project = board.Project?.Id;
            var content = await System.IO.File.ReadAllTextAsync(file.FullName);
            if (!board.Planning || board.Project?.Id != project) return;
            if (board.Goal != prior)
            {
                board.PlanStatus = "Import skipped because the goal changed. Choose the file again to replace it.";
                return;
            }
            board.Goal = content;
            board.PlanStatus = "Review imported text before sending it to Codex.";
        }
        catch (Exception error) { board.PlanStatus = error.Message; }
    }

    private void Refine(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is not Presentation.ViewModels.BoardViewModel board || board.Proposal.Length == 0) return;
        var rows = board.Proposal.Select(r => new
        {
            r.Number, r.Title, r.Description, r.Roadmap, r.Prerequisites, r.Priority
        });
        board.Goal = "Refine this backlog. Preserve dependencies and clarify acceptance criteria.\n" +
            System.Text.Json.JsonSerializer.Serialize(rows);
        board.PlanStatus = "Add your changes above, then generate again.";
    }

    private const int MAX_SPEC = 128 * 1024;
}
