using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Selkie.App.Views;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    private static void CheckWheelUp(FrameworkElement host)
    {
        if (SystemParameters.WheelScrollLines == 0) return;
        var scroll = Assert.Single(Descendants(host).OfType<ScrollViewer>());
        var position = scroll.VerticalOffset;
        Assert.True(position > 0);
        var input = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        };
        scroll.RaiseEvent(input);
        Assert.True(input.Handled);
        Pump(() => !SmoothScroll.IsMoving && scroll.VerticalOffset < position,
            () => $"{host.Name} remained at {scroll.VerticalOffset} after a wheel step.");
    }

    private static void CheckScrolling(Window win)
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
        Assert.False(SmoothScroll.Move(inner, 120, false, true, 3));
        Assert.True(SmoothScroll.Move(inner, -30, false, true, 3));
        Assert.True(SmoothScroll.Move(inner, -30, false, true, 3));
        Pump(() => !SmoothScroll.IsMoving && inner.VerticalOffset > 0);
        Assert.Equal(24, inner.VerticalOffset, 1);
        Assert.True(SmoothScroll.Move(inner, 120, false, false, 3));
        Pump(() => inner.VerticalOffset == 0);
        if (SystemParameters.WheelScrollLines != 0)
        {
            Wheel();
            Pump(() => !SmoothScroll.IsMoving && inner.VerticalOffset > 0);
            Assert.Equal(0, outer.VerticalOffset);
            content.ScrollToEnd();
            Pump(() => inner.VerticalOffset >= inner.ScrollableHeight);
            Wheel();
            Pump(() => !SmoothScroll.IsMoving && outer.VerticalOffset > 0);
        }
        Assert.True(SmoothScroll.Move(outer, -120, true, false, 3));
        Pump(() => outer.HorizontalOffset == 48);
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

        void Wheel()
        {
            var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
            {
                RoutedEvent = Mouse.PreviewMouseWheelEvent
            };
            inner.RaiseEvent(args);
            Assert.True(args.Handled);
        }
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
                    new WorkItem(project.Id, "Sample " + i)).ToArray();
                var lanes = new BoardLanes();
                var lane = lanes.Update(project, tasks, null)[(int)Stage.Todo];
                var timer = Stopwatch.StartNew();
                presenter.Content = lane;
                win.UpdateLayout();
                timer.Stop();
                var scroll = Assert.Single(Descendants(win).OfType<ScrollViewer>());
                var visible = Cards();
                Assert.InRange(visible.Length, 1, 32);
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
                scroll.ScrollToTop();
                Pump(() => Cards().Contains(lane.Cards[0]));
            }
            CheckScrolling(win);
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
