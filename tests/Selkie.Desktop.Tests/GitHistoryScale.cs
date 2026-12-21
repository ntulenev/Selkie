using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Selkie.Abstractions;
using Selkie.App.Views;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

internal static class GitHistoryScale
{
    internal static void Run(Window owner, string root)
    {
        var clock = Stopwatch.StartNew();
        var report = Path.Combine(root, "history-" + Guid.NewGuid().ToString("N") + ".log");
        var git = new GitWorkspace();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        long last = 0;
        long gap = 0;
        void Record(string text)
        {
            File.AppendAllText(report, $"{clock.ElapsedMilliseconds} ms  {text}  (max timer interval {gap} ms)\n");
            gap = 0;
        }
        timer.Tick += (_, _) =>
        {
            var now = clock.ElapsedMilliseconds;
            if (last > 0) gap = Math.Max(gap, now - last);
            last = now;
        };
        timer.Start();
        try
        {
            var project = new Project("Scale", new RepositoryPath(Path.Combine(root, "repo")));
            var history = new ProjectHistory(git, project);
            var window = Open(owner, history);
            try
            {
                Wait(window, history, () => history.Patch.Contains("Source00000.cs"));
                Assert.Equal(200, history.Rows.Count);
                Assert.Equal(250, history.Files.Length);
                Assert.Equal(10000, history.Folders[0].Count);
                var list = Children(window).OfType<ListBox>().Single(b => b.Items.Count == 250);
                var visible = Children(list).OfType<ListBoxItem>().Count();
                Assert.InRange(visible, 1, 100);
                Record($"First 200 commits, 10,000 files, {visible} realized file rows, first patch");
                history.LastFilesCommand.Execute(null);
                Wait(window, history, () => history.Files.Length > 0 && !history.HasNextFiles);
                list.SelectedIndex = list.Items.Count - 1;
                list.ScrollIntoView(list.SelectedItem);
                Wait(window, history, () => history.Patch.Contains("Source09999.cs"));
                Record("Last file patch");
                history.Selected = history.Rows[1];
                Wait(window, history, () => history.Truncated);
                Assert.Contains("example data line", history.Patch);
                Assert.InRange(history.Lines.Length, 1, 2001);
                Record($"Large patch visibly truncated at {history.Patch.Length} characters");
                history.Selected = history.Rows[2];
                Wait(window, history, () => history.Patch.Contains("record.txt"));
                Assert.False(history.Truncated);
                var selected = history.Selected;
                var lines = history.Lines;
                for (var index = 2; index <= 5; index++)
                {
                    history.OlderCommand.Execute(null);
                    Wait(window, history, () => !history.Loading);
                    Assert.Equal(index * 200, history.Rows.Select(r => r.Commit.Id).Distinct().Count());
                    Assert.Same(selected, history.Selected);
                    Assert.Same(lines, history.Lines);
                    Record(history.Status);
                }
                var deep = Task.Run(() => git.TimelineAsync(project.Path, true, 99800, 200, default));
                Wait(window, history, () => deep.IsCompleted);
                var page = deep.GetAwaiter().GetResult();
                Assert.False(page.More);
                Assert.Equal(200, page.Commits.Length);
                var oldest = page.Commits.Last();
                Assert.Equal("Update 1", oldest.Subject);
                Record("Reached root on final page");
                history.SearchField = CommitField.Hash;
                history.SearchTerm = oldest.Id[..12];
                history.SearchRepositoryCommand.Execute(null);
                Wait(window, history, () => !history.Loading);
                Assert.Equal(oldest.Id, Assert.Single(history.Rows).Commit.Id);
                Record("Found oldest commit by hash");
                history.SearchField = CommitField.Message;
                history.SearchTerm = "Update 1";
                history.SearchRepositoryCommand.Execute(null);
                Wait(window, history, () => !history.Loading);
                Assert.True(history.More);
                Assert.All(history.Rows, row => Assert.Contains("Update 1", row.Commit.Subject));
                Record("Found messages beyond the loaded graph");
            }
            finally { window.Close(); }

            var wide = new ProjectHistory(git, new Project("Wide", new RepositoryPath(Path.Combine(root, "wide"))));
            var wideWindow = Open(owner, wide);
            try
            {
                Wait(wideWindow, wide, () => wide.Patch.Contains("Source00000.cs"));
                Assert.Equal(12000, wide.Folders[0].Count);
                Record("12,000 long paths with first patch");
                wide.Folder = wide.Folders.Single(g => g.Path == "lib/119");
                Wait(wideWindow, wide, () => wide.Files.Length == 100);
                wide.FileFilter = "11999.cs";
                wide.FilterFilesCommand.Execute(null);
                Wait(wideWindow, wide, () => wide.Patch.Contains("Source11999.cs"));
                Assert.Single(wide.Files);
                Record("Last long path by directory and filter");
            }
            finally { wideWindow.Close(); }
        }
        finally
        {
            timer.Stop();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static GitHistoryWindow Open(Window owner, ProjectHistory history)
    {
        var window = new GitHistoryWindow(owner, history)
        {
            ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000, Top = -30000
        };
        window.Show();
        return window;
    }

    private static void Wait(Window window, ProjectHistory history, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(90))
                throw new TimeoutException(
                    $"{history.Status} {history.Detail} {history.Patch[..Math.Min(80, history.Patch.Length)]}");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
        }
        window.UpdateLayout();
    }

    private static IEnumerable<DependencyObject> Children(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var nested in Children(child)) yield return nested;
        }
    }
}
