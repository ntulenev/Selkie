using System.IO;
using System.Windows;
using Selkie.Persistence;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Shows local disk usage and assigns additional keyboard shortcuts without overriding built-in bindings.
/// </summary>
public partial class DailyWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal DailyWindow(Window owner, BoardViewModel board)
    {
        InitializeComponent();
        Owner = owner;
        WindowBounds.Fit(this);
        _board = board;
        Action.ItemsSource = new[] { "Terminals", "Studio", "Memory", "New task", "Project chat" }
            .Select(s => new Choice(s, s));
        Action.SelectedIndex = 0;
        UpdateKeys();
        Loaded += Scan;
        Closed += (_, _) => _stop.Cancel();
    }

    private async void Scan(object sender, RoutedEventArgs e)
    {
        if (_board.Project is not { } project) return;
        var paths = _board.Roadmap.Where(t => t.Isolated).Select(t => GitWorkspace.Location(project, t))
            .Prepend(project.Path.Value).Distinct().ToArray();
        try
        {
            Usage.Text = await Task.Run(() => string.Join("\n\n", paths.Where(p => Directory.Exists(p) &&
                !File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)).Select(p =>
            {
                var files = new DirectoryInfo(p).EnumerateFiles("*", new EnumerationOptions
                {
                    RecurseSubdirectories = true, IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint
                });
                long bytes = 0;
                foreach (var file in files)
                {
                    _stop.Token.ThrowIfCancellationRequested();
                    bytes += file.Length;
                }
                return $"{bytes / MiB:N1} MiB   ·   {p}";
            })));
        }
        catch (Exception ex) { Usage.Text = ex.GetBaseException().Message; }
    }

    private async void ReviewOutputs(object sender, RoutedEventArgs e)
    {
        if (_board.Project is not { } project) return;
        IsEnabled = false;
        StorageStatus.Text = "Checking Git and measuring build outputs…";
        try
        {
            Outputs.ItemsSource = null;
            _outputs = await Task.Run(() => Hosting.OutputReview.Discover(project.Path.Value, _stop.Token));
            Outputs.ItemsSource = _outputs.Select(p => new Choice(p.Relative, $"{p.Bytes / MiB:N1} MiB   ·   {p.Relative}"));
            Outputs.SelectedIndex = 0;
            StorageStatus.Text = $"{_outputs.Count} directories · {_outputs.Sum(o => o.Bytes) / MiB:N1} MiB";
        }
        catch (Exception ex) { StorageStatus.Text = ex.GetBaseException().Message; }
        finally { IsEnabled = true; }
    }

    private async void RecycleOutput(object sender, RoutedEventArgs e)
    {
        if (_board.Project is not { } project || Outputs.SelectedIndex < 0) return;
        var selected = _outputs[Outputs.SelectedIndex];
        var path = Path.Combine(project.Path.Value, selected.Relative);
        if (_board.Roadmap.Any(t => t.Stage == Models.Board.Stage.InProgress))
        { StorageStatus.Text = "Wait for project tasks to finish."; return; }
        if (Dialogs.Confirm(this, $"Remove all contents of {path}? Stop builds and services first. " +
            "Windows may permanently delete files if recycling is unavailable.", "Clean build output",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        IsEnabled = false;
        try
        {
            await Task.Run(() => selected.Recycle(project.Path.Value, _stop.Token));
            StorageStatus.Text = $"Removed {selected.Relative}. Run a normal build to regenerate it.";
            Scan(sender, e);
        }
        catch (Exception ex) { StorageStatus.Text = ex.GetBaseException().Message; }
        finally { Outputs.ItemsSource = null; IsEnabled = true; }
    }

    private void UpdateKeys() => Bindings.Text = string.Join("    ", _board.Workspace.QuickKeys.Select(k =>
        $"Ctrl+Alt+{k.Key} · {k.Value}"));

    private void Assign(object sender, RoutedEventArgs e)
    {
        if (Letter.Text.Length != 1 || !char.IsAsciiLetter(Letter.Text[0]))
        { Bindings.Text = "Choose a letter from A to Z."; return; }
        _board.Workspace.QuickKeys[Letter.Text.ToUpperInvariant()] = ((Choice)Action.SelectedItem).Value;
        _board.SaveLayout();
        UpdateKeys();
    }

    private void Forget(object sender, RoutedEventArgs e)
    {
        _board.Workspace.QuickKeys.Remove(Letter.Text.ToUpperInvariant());
        _board.SaveLayout();
        UpdateKeys();
    }

    private List<Hosting.OutputReview> _outputs = [];
    private const double MiB = 1024 * 1024;
    private readonly BoardViewModel _board;
    private readonly CancellationTokenSource _stop = new();
}
