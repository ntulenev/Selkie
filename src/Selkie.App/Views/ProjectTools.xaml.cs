using System.Windows;
using System.Windows.Input;
using Selkie.Abstractions;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Shows a cancellable inspection for one selected project.
/// </summary>
public partial class ProjectTools : Window
{
    internal ProjectTools(Window owner, BoardViewModel board, IEnvironmentProbe probe)
    {
        InitializeComponent();
        Owner = owner;
        _board = board;
        _probe = probe;
        _project = board.Project ?? throw new InvalidOperationException("Select a project first.");
        DataContext = _project;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Closed += (_, _) => _lifetime.Cancel();
        Loaded += Inspect;
    }

    private async void Inspect(object sender, RoutedEventArgs e)
    {
        if (!Run.IsEnabled) return;
        Run.IsEnabled = false;
        Status.Text = "Checking local tools…";
        Findings.ItemsSource = null;
        try
        {
            var results = await Task.Run(() => _probe.InspectAsync(_project, _lifetime.Token));
            Findings.ItemsSource = results;
            Status.Text = results.Any(f => f.Blocks) ? "Resolve blocked checks before starting work." :
                results.Any(f => f.Warning) ? "Required checks passed. Review the warnings above." :
                "All checks passed.";
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) { Status.Text = error.GetBaseException().Message; }
        finally { Run.IsEnabled = true; }
    }

    private async void Preview(object sender, RoutedEventArgs e)
    {
        ContextPreview.Text = "Reading project context…";
        try
        {
            var text = await _board.PreviewContextAsync(_project, _lifetime.Token);
            ContextPreview.Text = text.Length == 0 ? "No context configured in Project settings." : text;
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) { ContextPreview.Text = error.GetBaseException().Message; }
    }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private void MoveWindow(object sender, MouseButtonEventArgs e) => DragMove();

    private readonly CancellationTokenSource _lifetime = new();
    private readonly BoardViewModel _board;
    private readonly Project _project;
    private readonly IEnvironmentProbe _probe;
}
