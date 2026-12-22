using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Selkie.App;
using Selkie.App.Views;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    private static void CheckCompactBoard(MainWindow window, BoardViewModel board)
    {
        var original = window.RenderSize;
        var hidden = board.Workspace.SidebarHidden;
        var selected = board.Selected!;
        foreach (var (width, height) in new[] { (1060, 670), (960, 600) })
        {
            window.Width = width;
            window.Height = height;
            window.UpdateLayout();
            Assert.Equal(width, window.ActualWidth);
            Assert.Equal(height, window.ActualHeight);
            Assert.False(window.Projects.IsVisible);
            Assert.True(window.StagePicker.IsVisible);
            Assert.Equal((int)selected.Stage, window.StagePicker.SelectedIndex);
            Assert.Equal(1, VisibleLanes());
            Assert.Contains(Descendants(window.BoardLanes).OfType<Button>(), b =>
                b.IsVisible && b.DataContext is Card { Selected: true } && b.ActualWidth > width / 2);
            window.ToggleSidebar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.True(window.Projects.IsVisible);
            Assert.Equal(hidden, board.Workspace.SidebarHidden);
            window.ToggleSidebar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.StagePicker.SelectedIndex = (int)Stage.Todo;
            window.UpdateLayout();
            Assert.Equal(1, VisibleLanes());
            Assert.Same(selected, board.Selected);
            Assert.True(window.RevealCard.IsVisible);
            board.RefreshIfChanged();
            Assert.Equal((int)Stage.Todo, window.StagePicker.SelectedIndex);
            window.RevealCard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((int)selected.Stage, window.StagePicker.SelectedIndex);
            window.StagePicker.SelectedIndex = (int)Stage.InProgress;
            board.PickMatchCommand.Execute(new Selkie.Presentation.TaskAlert(board.Project!, selected));
            window.UpdateLayout();
            Assert.Equal((int)selected.Stage, window.StagePicker.SelectedIndex);
            Assert.False(window.RevealCard.IsVisible);
        }
        var last = board.Lanes[(int)Stage.Todo].Cards.Last().Task;
        board.PickMatchCommand.Execute(new Selkie.Presentation.TaskAlert(board.Project!, last));
        Pump(() => Descendants(window.BoardLanes).OfType<Button>().Any(b =>
            b.IsVisible && b.DataContext is Card { Selected: true } card && card.Task.Id == last.Id &&
            b.TranslatePoint(new Point(), window.BoardLanes).Y >= 0 &&
            b.TranslatePoint(new Point(0, b.ActualHeight), window.BoardLanes).Y <= window.BoardLanes.ActualHeight + 1));
        board.PickMatchCommand.Execute(new Selkie.Presentation.TaskAlert(board.Project!, selected));
        window.UpdateLayout();
        Assert.False(window.Inspector.QueueExplanationNote.IsVisible);
        Assert.False(window.Inspector.PrerequisitesNote.IsVisible);
        var reply = window.Inspector.Reply;
        var summary = window.Inspector.SummaryPanel;
        Assert.Equal(selected.Result, reply.SourceText);
        Assert.InRange(reply.TranslatePoint(new Point(), summary).Y, 0, summary.ViewportHeight - reply.FontSize);
        Render(window, "compact-board");
        var themes = Application.Current.Resources.MergedDictionaries;
        var dark = themes[0];
        try
        {
            themes[0] = new ResourceDictionary
            {
                Source = new Uri("/Selkie.App;component/Themes/Light.xaml", UriKind.Relative)
            };
            Assert.Same(themes[0]["Sidebar"], window.TitleBar.Background);
            Render(window, "compact-board-light");
            Assert.Equal(1, VisibleLanes());
        }
        finally { themes[0] = dark; }
        window.Width = original.Width;
        window.Height = original.Height;
        window.UpdateLayout();
        Assert.Equal(board.Lanes.Length, VisibleLanes());
        Assert.False(window.StagePicker.IsVisible);
        Assert.Equal(!hidden, window.Projects.IsVisible);
        Assert.Same(selected, board.Selected);

        int VisibleLanes() => Enumerable.Range(0, board.Lanes.Length).Count(i =>
            window.BoardLanes.ItemContainerGenerator.ContainerFromIndex(i) is UIElement { IsVisible: true });
    }

    private static void CheckWorkIndicator(Window owner)
    {
        var indicator = new WorkIndicator();
        var window = new Window
        {
            Owner = owner, Top = -30000, Left = -30000, Width = 260, Height = 140,
            ShowInTaskbar = false, ShowActivated = false, Content = indicator,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        try
        {
            window.Show();
            indicator.Busy = true;
            Assert.False(indicator.Display.IsVisible);
            indicator.Busy = false;
            Assert.False(indicator.Display.IsVisible);
            indicator.Busy = true;
            Pump(() => indicator.Display.IsVisible);
            Assert.True(indicator.Ring.IsVisible);
            var motion = SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
            Assert.Equal(motion, indicator.Ring.RenderTransform.HasAnimatedProperties);
            indicator.Busy = false;
            Assert.False(indicator.Ring.RenderTransform.HasAnimatedProperties);
            indicator.BackgroundWork = true;
            indicator.Busy = true;
            Pump(() => indicator.Display.IsVisible);
            Assert.Equal(motion, indicator.Track.IsVisible);
            Assert.Equal(motion, indicator.Segment.RenderTransform.HasAnimatedProperties);
            indicator.Visibility = Visibility.Collapsed;
            Assert.False(indicator.Segment.RenderTransform.HasAnimatedProperties);
        }
        finally { window.Close(); }
    }

    private static void CheckWheelUp(FrameworkElement host)
    {
        if (SystemParameters.WheelScrollLines == 0) return;
        // The routed wheel handler reads the physical keyboard even for synthetic wheel events.
        Pump(() => Keyboard.Modifiers == ModifierKeys.None);
        var scroll = Assert.Single(Descendants(host).OfType<ScrollViewer>());
        var position = scroll.VerticalOffset;
        Assert.True(position > 0);
        var input = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        };
        scroll.RaiseEvent(input);
        Assert.True(input.Handled, $"{host.Name} wheel was ignored at {position}/{scroll.ScrollableHeight}, " +
            $"modifiers {Keyboard.Modifiers}, vertical scrolling {scroll.VerticalScrollBarVisibility}.");
        Pump(() => !SmoothScroll.IsMoving && scroll.VerticalOffset < position,
            () => $"{host.Name} remained at {scroll.VerticalOffset} after a wheel step.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NestedWheelReachesParentAtBoundary(bool animated)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var win = new Window
                {
                    Top = -30000, Left = -30000, Width = 342, Height = 560,
                    ShowInTaskbar = false, ShowActivated = false,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                try
                {
                    win.Show();
                    CheckScrolling(win, animated);
                }
                finally { win.Close(); }
                completion.SetResult();
            }
            catch (Exception error) { completion.SetException(error); }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromMinutes(1));
    }

    private static void CheckScrolling(Window win, bool animated)
    {
        var content = new TextBox
        {
            Text = string.Join("\r\n", Enumerable.Range(1, 200)),
            Height = 140, Width = 260, AcceptsReturn = true, IsReadOnly = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var panel = new StackPanel { Height = 2500, Width = 1200, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(content);
        var outer = new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        win.Content = outer;
        win.UpdateLayout();
        var inner = Assert.Single(Descendants(content).OfType<ScrollViewer>());
        Assert.False(SmoothScroll.Route(null, -120, ModifierKeys.None, animated, 3));
        Assert.False(SmoothScroll.Route(new System.Windows.Documents.Run("Detached"), -120,
            ModifierKeys.None, animated, 3));
        Assert.False(SmoothScroll.Route(new TextBox(), -120, ModifierKeys.None, animated, 3));
        Assert.True(SmoothScroll.Route(content, -120, ModifierKeys.None, true, 3));
        Assert.False(SmoothScroll.Move(inner, 120, false, true, 3));
        Assert.False(SmoothScroll.IsMoving);
        Assert.True(SmoothScroll.Move(inner, -120, false, true, 3));
        Assert.True(SmoothScroll.Move(inner, -120, false, false, -1));
        Pump(() => !SmoothScroll.IsMoving && inner.VerticalOffset > 0);
        Assert.Equal(inner.ViewportHeight, inner.VerticalOffset, 1);
        inner.ScrollToTop();
        Pump(() => inner.VerticalOffset == 0);
        Assert.False(SmoothScroll.Move(inner, 120, false, true, 3));
        Assert.True(SmoothScroll.Move(inner, -30, false, true, 3));
        Assert.True(SmoothScroll.Move(inner, -30, false, true, 3));
        Pump(() => !SmoothScroll.IsMoving && inner.VerticalOffset > 0);
        Assert.Equal(24, inner.VerticalOffset, 1);
        Assert.True(SmoothScroll.Move(inner, 120, false, false, 3));
        Pump(() => inner.VerticalOffset == 0);
        CheckDirectWheel(win, inner, outer);
        Assert.False(SmoothScroll.Route(inner, -120, ModifierKeys.Control, animated, 3));
        Assert.False(SmoothScroll.Route(inner, 0, ModifierKeys.None, animated, 3));
        Assert.True(SmoothScroll.Route(inner, -120, ModifierKeys.None, animated, 0));
        Assert.Equal(0, inner.VerticalOffset);
        Wheel(ModifierKeys.None);
        Pump(() => !SmoothScroll.IsMoving && inner.VerticalOffset > 0, Diagnostics);
        Assert.Equal(0, outer.VerticalOffset);
        content.ScrollToEnd();
        Pump(() => inner.VerticalOffset >= inner.ScrollableHeight, Diagnostics);
        Wheel(ModifierKeys.None);
        Pump(() => !SmoothScroll.IsMoving && outer.VerticalOffset > 0, Diagnostics);
        Wheel(ModifierKeys.Shift);
        Pump(() => !SmoothScroll.IsMoving && outer.HorizontalOffset == 48, Diagnostics);
        Assert.True(SmoothScroll.Route(inner, 120, ModifierKeys.None, animated, 3));
        Pump(() => !SmoothScroll.IsMoving && inner.VerticalOffset < inner.ScrollableHeight, Diagnostics);
        content.ScrollToEnd();
        Pump(() => inner.VerticalOffset >= inner.ScrollableHeight);
        LiveOutput.Update(content, content.Text + "\r\nend");
        win.UpdateLayout();
        Pump(() => inner.VerticalOffset >= inner.ScrollableHeight);
        inner.PageUp();
        Pump(() => inner.VerticalOffset < inner.ScrollableHeight);
        content.Select(0, 3);
        win.UpdateLayout();
        var selection = content.SelectedText;
        var position = inner.VerticalOffset;
        LiveOutput.Update(content, content.Text + "\r\nanother");
        win.UpdateLayout();
        Assert.Equal(position, inner.VerticalOffset);
        Assert.Equal(selection, content.SelectedText);

        CheckRollover(win, content, false);
        CheckRollover(win, content, true);

        void Wheel(ModifierKeys keys) =>
            Assert.True(SmoothScroll.Route(inner, -120, keys, animated, 3), Diagnostics());

        string Diagnostics() =>
            $"Animated={animated}, moving={SmoothScroll.IsMoving}, actual keys={Keyboard.Modifiers}, " +
            $"system lines={SystemParameters.WheelScrollLines}, inner={inner.VerticalOffset}/{inner.ScrollableHeight}, " +
            $"outer={outer.VerticalOffset}/{outer.ScrollableHeight}, horizontal={outer.HorizontalOffset}.";
    }

    private static void CheckDirectWheel(Window win, ScrollViewer inner, ScrollViewer outer)
    {
        Assert.True(SmoothScroll.Move(inner, -30, false, false, 3));
        Assert.True(SmoothScroll.Move(inner, -30, false, false, 3));
        Assert.True(SmoothScroll.Move(outer, -30, true, false, 3));
        Assert.True(SmoothScroll.Move(outer, -30, false, false, 3));
        Assert.True(SmoothScroll.Move(outer, -30, true, false, 3));
        win.UpdateLayout();
        Assert.Equal(24, inner.VerticalOffset, 1);
        Assert.Equal(24, outer.HorizontalOffset, 1);
        Assert.Equal(12, outer.VerticalOffset, 1);

        Assert.True(SmoothScroll.Move(inner, 30, false, false, 3));
        Assert.True(SmoothScroll.Move(inner, 30, false, false, 3));
        Assert.False(SmoothScroll.Move(inner, 30, false, false, 3));
        Assert.True(SmoothScroll.Move(outer, 30, false, false, 3));
        Assert.True(SmoothScroll.Move(outer, 60, true, false, 3));
        win.UpdateLayout();
        Assert.Equal(0, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);
        Assert.Equal(0, outer.HorizontalOffset);

        Assert.True(SmoothScroll.Move(inner, -30, false, false, 3));
        Assert.True(SmoothScroll.Move(inner, 30, false, false, 3));
        win.UpdateLayout();
        Assert.Equal(0, inner.VerticalOffset);
        inner.ScrollToEnd();
        win.UpdateLayout();
        Assert.False(SmoothScroll.Move(inner, -30, false, false, 3));
        inner.ScrollToTop();
        win.UpdateLayout();
    }

    private static void CheckRollover(Window win, TextBox content, bool wrapped)
    {
        var transcript = new Transcript();
        var task = WorkItemId.New();
        var message = "Repeated output " + new string('x', 70) + "\r\nSecond line";
        var entries = Enumerable.Range(1, HistoryPage.SIZE + 3).Select(i => new Entry
        {
            Id = i, WorkItemId = task, Source = "Tests", At = DateTime.UnixEpoch,
            Text = wrapped ? message : $"Test-{i:000}"
        }).ToArray();
        content.TextWrapping = wrapped ? TextWrapping.Wrap : TextWrapping.NoWrap;
        var page = transcript.Read(new HistoryPage(entries[..^3], false, false), task);
        LiveOutput.SetTranscript(content, page);
        win.UpdateLayout();
        var rowLength = page.Text.IndexOf("\r\n00:00:00", StringComparison.Ordinal) + Environment.NewLine.Length;
        var label = wrapped ? "Second line" : "Test-100";
        var selected = page.Text.IndexOf(label, rowLength * 99, StringComparison.Ordinal);
        content.Select(selected, label.Length);
        content.ScrollToLine(content.GetLineIndexFromCharacterIndex(selected) - 2);
        win.UpdateLayout();
        var first = content.GetCharacterIndexFromLineIndex(content.GetFirstVisibleLineIndex());
        Assert.Equal(label, content.SelectedText);
        var shift = wrapped ? 3 : 1;
        var next = transcript.Read(new HistoryPage(entries[shift..(HistoryPage.SIZE + shift)], true, false), task);
        LiveOutput.SetTranscript(content, next);
        win.UpdateLayout();
        Assert.Equal(label, content.SelectedText);
        Assert.Equal(selected - rowLength * shift, content.SelectionStart);
        Assert.Equal(first - rowLength * shift, content.GetCharacterIndexFromLineIndex(
            content.GetFirstVisibleLineIndex()));

        // Identical text on the next page must not turn a dropped event into a different selection.
        LiveOutput.SetTranscript(content, page);
        win.UpdateLayout();
        content.Select(0, 5);
        LiveOutput.SetTranscript(content, next);
        win.UpdateLayout();
        Assert.Empty(content.SelectedText);
        content.ScrollToEnd();
        win.UpdateLayout();
        LiveOutput.SetTranscript(content, page);
        win.UpdateLayout();
        Assert.True(LiveOutput.AtEnd(content));
    }

    private static void CheckVirtualBoard(Window owner)
    {
        var presenter = new ContentControl { ContentTemplate = (DataTemplate)owner.FindResource("Lane") };
        var win = new Window
        {
            Owner = owner, Top = -30000, Left = -30000, Width = 342, Height = 560,
            ShowInTaskbar = false, ShowActivated = false, Content = presenter,
            WindowStartupLocation = WindowStartupLocation.Manual, FontSize = 14
        };
        try
        {
            win.Show();
            var project = new Project("Prototype", new RepositoryPath(Path.GetTempPath()));
            var measurements = new List<string>();
            foreach (var size in new[] { 8, 500, 5000 })
            {
                var tasks = Enumerable.Range(1, size).Select(i =>
                    new WorkItem(project.Id, "Sample " + i).WithFullAccess(true)).ToArray();
                var lanes = new BoardLanes();
                var lane = lanes.Update(project, tasks, null)[(int)Stage.Todo];
                var timer = Stopwatch.StartNew();
                presenter.Content = lane;
                win.UpdateLayout();
                timer.Stop();
                var scroll = Assert.Single(Descendants(win).OfType<ScrollViewer>());
                var visible = Cards();
                Assert.InRange(visible.Length, 1, 32);
                var firstButton = Descendants(win).OfType<Button>().First(b => b.DataContext is Card);
                var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(firstButton);
                Assert.Contains(((Card)firstButton.DataContext).Task.Title, peer.GetName());
                Assert.Contains("Full access", peer.GetName());
                Assert.Contains(lane.Cards[0], visible);
                measurements.Add(
                    $"{size} cards, {visible.Length} controls, initial layout {timer.ElapsedMilliseconds}ms");
                timer.Restart();
                for (var index = 0; index < 20; index++)
                {
                    var selected = tasks[index % 2];
                    var updated = lanes.Update(project, tasks.ToArray(), selected.Id);
                    Assert.Same(lane, updated[(int)Stage.Todo]);
                    Assert.True(lane.Cards[index % 2].Selected);
                    win.UpdateLayout();
                }
                timer.Stop();
                measurements.Add($"20 visible selection changes in {timer.ElapsedMilliseconds}ms");
                Assert.True(SmoothScroll.Move(scroll, -120, false, true, 3));
                Pump(() => !SmoothScroll.IsMoving && scroll.VerticalOffset > 0);
                scroll.ScrollToEnd();
                Pump(() => Cards().Contains(lane.Cards[^1]));
                Assert.InRange(Cards().Length, 1, 32);
                var count = 0;
                lane.Cards.CollectionChanged += (_, _) => count++;
                var original = lane.Cards[^1];
                var notices = new List<string?>();
                original.PropertyChanged += (_, args) => notices.Add(args.PropertyName);
                var before = scroll.VerticalOffset;
                var run = new PlanRun { Cards = [tasks[0].Id], Used = 88 };
                var running = project with { Policy = project.Policy with { LastPlan = run } };
                lanes.Update(running, tasks, tasks[1].Id);
                var usage = running with { Policy = running.Policy with { LastPlan = run with { Used = 89 } } };
                timer.Restart();
                lanes.Update(usage, tasks.ToArray(), tasks[1].Id);
                win.UpdateLayout();
                timer.Stop();
                measurements.Add($"Usage change, {count} collection events in {timer.ElapsedMilliseconds}ms");
                Assert.Equal(0, count);
                Assert.Empty(notices);
                Assert.Same(original, lane.Cards[^1]);
                Assert.Same(usage.Policy, original.Policy);
                Assert.Equal(before, scroll.VerticalOffset);
                Assert.Equal("Full access", original.Access.Label);
                var limited = usage with { Policy = usage.Policy with { RequireSandbox = true } };
                lanes.Update(limited, tasks, tasks[1].Id);
                Assert.Same(original, lane.Cards[^1]);
                Assert.Equal("Grant restricted", original.Access.Label);
                Assert.Equal(nameof(Card.Access), Assert.Single(notices));
                lanes.Update(usage, tasks, tasks[1].Id);
                Assert.Equal("Full access", original.Access.Label);
                Assert.Equal(2, notices.Count);
                Assert.Equal(0, count);
                scroll.ScrollToTop();
                Pump(() => Cards().Contains(lane.Cards[0]));
            }
            var directory = Environment.GetEnvironmentVariable("SELKIE_SCREENSHOTS");
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                File.WriteAllLines(Path.Combine(directory, "board-layout.txt"), measurements);
            }
        }
        finally { win.Close(); }

        Card[] Cards() => Descendants(win).OfType<Button>().Select(b => b.DataContext).OfType<Card>().ToArray();
    }
}
