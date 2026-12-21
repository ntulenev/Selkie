using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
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
                var lane = new Lane("Queued", "Green", Enumerable.Range(1, size).Select(i =>
                    new Card(new WorkItem(project.Id, "Sample " + i), false, project.Policy)).ToArray());
                var timer = Stopwatch.StartNew();
                presenter.Content = lane;
                win.UpdateLayout();
                timer.Stop();
                var scroll = Assert.Single(Descendants(win).OfType<ScrollViewer>());
                var visible = Cards();
                Assert.InRange(visible.Length, 1, 32);
                Assert.Contains(lane.Cards[0], visible);
                measurements.Add($"{size} cards, {visible.Length} controls, initial layout {timer.ElapsedMilliseconds}ms");
                scroll.ScrollToEnd();
                Pump(() => Cards().Contains(lane.Cards[^1]));
                Assert.InRange(Cards().Length, 1, 32);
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
