using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Presents task details, conversation, review actions and logs without losing the board selection.
/// </summary>
public partial class TaskReader : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    /// <summary>
    /// Opens the reader on the requested tab using the board's live bindings.
    /// </summary>
    /// <param name="owner">
    /// Board window that owns the current selection.
    /// </param>
    /// <param name="showLog">
    /// Whether to start on the execution log.
    /// </param>
    public TaskReader(Window owner, bool showLog)
    {
        ArgumentNullException.ThrowIfNull(owner);
        InitializeComponent();
        Owner = owner;
        DataContext = owner.DataContext;
        (showLog ? LogTab : DetailsTab).IsChecked = true;
    }

    private void DiscardFeedback(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel board || board.Feedback.Length == 0 && board.FeedbackFiles.Count == 0)
            return;
        if (Dialogs.Confirm(this, "Discard the unsent message and its screenshots?", "Review feedback",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, "Discard draft") == MessageBoxResult.Yes)
            board.DiscardFeedbackCommand.Execute(null);
    }

    private void ConfirmGit(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Changes: { } changes } board || board.GitCommand.IsRunning) return;
        var action = (string)((Button)sender).Tag;
        if (action == "CommitSelected" && board.SelectedPaths().Length == 0)
        {
            board.GitStatus = "Check at least one pending file.";
            return;
        }
        var prompt = action switch
        {
            "MergeAndAccept" => $"Merge {changes.Commit} into {changes.Target} and mark this task done?\n" +
                "This may start dependent tasks if scheduling is enabled. No push or worktree removal.",
            "Merge" => $"Merge commit {changes.Commit} into {changes.Target} in the main checkout?",
            "CreatePull" => $"Create a draft PR on github.com/{changes.Repository}?\n" +
                $"{changes.Branch} → {changes.Target}\nTitle: {board.Selected?.Title}",
            "Cleanup" => $"Remove the merged worktree at {changes.Directory}? The branch will be retained.",
            "Push" => $"Push commit {changes.Commit} to origin/{changes.Branch}?",
            "CommitSelected" => "Commit the current contents of these files?\n\n" +
                string.Join(Environment.NewLine, board.SelectedPaths()),
            "Commit" => $"Stage and commit all changes, including untracked files, in {changes.Directory}?",
            _ => throw new ArgumentException("Unknown Git action.")
        };
        if (Dialogs.Confirm(this, prompt, "Confirm Git action", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes &&
            ReferenceEquals(board.Changes, changes))
            board.GitCommand.Execute(action);
    }

    private void OpenPull(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Changes: { } changes } board) return;
        if (changes.PullUrl == null)
        {
            board.GitStatus = "Check PR status first, then click the repository name to open the PR.";
            return;
        }
        try
        {
            if (Uri.TryCreate(changes.PullUrl, UriKind.Absolute, out var url) &&
                url.Scheme == Uri.UriSchemeHttps && url.Host == "github.com")
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri)
                    { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception error) { board.GitStatus = error.Message; }
    }

    private void DraftResolution(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Changes: { HasConflicts: true } review, CanContinue: true } board)
            return;
        DraftFeedback(board, $"Inspect the merge conflicts with {review.Target} at {review.TargetCommit}. " +
            "Reconcile the affected files in this task checkout, preserve both intended changes and run tests. " +
            "Leave the project checkout untouched. Do not commit or push. Report anything requiring a decision.\n" +
            $"Requested approach: {((ComboBoxItem)Strategy.SelectedItem).Content}.\n" + review.Conflicts);
    }

    private void DraftNotes(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { CanContinue: true } board) return;
        if (board.Notes.Length == 0)
        {
            board.GitStatus = "Select a diff line and add a comment first.";
            return;
        }
        DraftFeedback(board, string.Join("\n\n", board.Notes.Select(n => n.Feedback)));
    }

    private void DraftFeedback(BoardViewModel board, string text)
    {
        board.Feedback = string.IsNullOrWhiteSpace(board.Feedback) ? text : board.Feedback + "\n\n" + text;
        ChatTab.IsChecked = true;
        FeedbackBox.Focus();
    }

    private void ChooseEditor(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel board) return;
        try
        {
            var choice = ExternalEditor.Choose();
            if (choice.Length == 0) return;
            board.Workspace.EditorPath = choice;
            board.SaveLayout();
            board.GitStatus = $"Editor selected   ·   {choice}";
        }
        catch (Exception error) { board.GitStatus = error.Message; }
    }

    private void OpenEditor(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Changes: { } changes, CurrentFile: { } row } board) return;
        if (string.IsNullOrEmpty(board.Workspace.EditorPath)) ChooseEditor(sender, e);
        if (string.IsNullOrEmpty(board.Workspace.EditorPath)) return;
        try { ExternalEditor.Open(board.Workspace.EditorPath, changes.Directory, row.File.Path); }
        catch (Exception error) { board.GitStatus = error.Message; }
    }

    private void OpenFolder(object sender, RoutedEventArgs e)
    {
        if (DataContext is not BoardViewModel { Changes: { } changes } ||
            !System.IO.Directory.Exists(changes.Directory))
            return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(changes.Directory)
                { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            Dialogs.Confirm(this, error.Message, "Open folder");
        }
    }

    private void FollowConversation(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource != sender || e.ExtentHeightChange <= 0) return;
        var view = (ScrollViewer)sender;
        if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - e.ExtentHeightChange) view.ScrollToEnd();
    }

    private void FollowOutput(object sender, TextChangedEventArgs e)
    {
        if (Log.SelectionLength == 0 && Log.VerticalOffset + Log.ViewportHeight >= Log.ExtentHeight)
            Log.ScrollToEnd();
    }

    private void HandleEscape(object sender, KeyEventArgs e)
    {
        if (FeedbackBox.IsKeyboardFocusWithin && DataContext is BoardViewModel board)
            ScreenshotPaste.Handle(e, board, true);
        if (e.Key is not (Key.Escape or Key.F11)) return;
        e.Handled = true;
        Close();
    }

    private void ExitReader(object sender, RoutedEventArgs e) => Close();
}
