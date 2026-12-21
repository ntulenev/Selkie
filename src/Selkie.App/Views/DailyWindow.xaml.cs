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

    private const double MiB = 1024 * 1024;
    private readonly BoardViewModel _board;
    private readonly CancellationTokenSource _stop = new();
}
