using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using Selkie.App.Hosting;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Hosts explicit backup, recovery, log retention and local diagnostics actions.
/// </summary>
public partial class DataWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal DataWindow(Window owner, BoardViewModel board, IWorkspaceArchive archive)
    {
        InitializeComponent();
        Owner = owner;
        _archive = archive;
        _board = board;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        var limits = board.Workspace.Machine;
        Workers.Text = limits.Workers.ToString();
        Budget.Text = limits.DailyTokens.ToString();
        StartHour.Text = limits.From.ToString();
        EndHour.Text = limits.To.ToString();
        Pressure.IsChecked = limits.Pressure;
        Backups.ItemsSource = Enumerable.Range(0, Selkie.Presentation.WorkspaceData.MaximumBackups + 1)
            .Select(i => new Choice(i.ToString(), i == 0 ? "Off" : $"Keep {i} backups")).ToList();
        Backups.SelectedIndex = board.Workspace.BackupCount;
        Retention.ItemsSource = _intervals.Select(days =>
            new Choice(days.ToString(), days == 0 ? "Keep all logs" : $"Keep {days} days")).ToList();
        Retention.SelectedIndex = Math.Max(0, Array.IndexOf(_intervals, board.Workspace.RetentionDays));
        Status.Text = archive.Pending ? "Restore scheduled for the next launch." : "No restore scheduled.";
        CancelRestore.IsEnabled = archive.Pending;
        Closing += (_, args) => args.Cancel = !Panel.IsEnabled;
    }

    private Task RunAsync(Action work, string success) => RunAsync(() =>
    {
        work();
        return success;
    });

    private async Task RunAsync(Func<string> work)
    {
        Panel.IsEnabled = false;
        Status.Text = "Working…";
        try
        {
            Status.Text = await Task.Run(work);
        }
        catch (InvalidDataException error) { Status.Text = error.Message; }
        catch (Exception error) { Status.Text = error.GetBaseException().Message; }
        finally
        {
            Panel.IsEnabled = true;
            CancelRestore.IsEnabled = _archive.Pending;
        }
    }

    private string? Destination(string name)
    {
        var dialog = new SaveFileDialog
        {
            Filter = FILTER, FileName = $"Selkie-{name}-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
        };
        if (!Dialogs.Pick(this, dialog)) return null;
        if (!File.Exists(dialog.FileName)) return dialog.FileName;
        Status.Text = "Choose a new filename to keep the existing archive.";
        return null;
    }

    private async void Backup(object sender, RoutedEventArgs e)
    {
        if (Destination("backup") is not { } path) return;
        try { await _board.SaveRetentionAsync(_board.Workspace.RetentionDays); }
        catch (Exception error) { Status.Text = error.Message; return; }
        await RunAsync(() => _archive.Backup(path), $"Saved {path}");
    }

    private async void Export(object sender, RoutedEventArgs e)
    {
        if (Destination("diagnostics") is { } path)
            await RunAsync(() => _archive.ExportDiagnostics(path), $"Saved {path}");
    }

    private async void Restore(object sender, RoutedEventArgs e)
    {
        if (!_board.CanStageRestore)
        {
            Status.Text = "Pause scheduling and finish or stop active tasks before restoring.";
            return;
        }
        var dialog = new OpenFileDialog { Filter = FILTER };
        if (!Dialogs.Pick(this, dialog)) return;
        try { await _board.SaveRetentionAsync(_board.Workspace.RetentionDays); }
        catch (Exception error) { Status.Text = error.Message; return; }
        var path = dialog.FileName;
        await RunAsync(() => _archive.Stage(path, summary => Dispatcher.Invoke(() => Confirm(summary)))
            ? "Validated. Restore scheduled for the next launch."
            : "No change to the restore schedule.");

        bool Confirm(RestorePreview summary)
        {
            if (!_board.CanStageRestore) throw new InvalidOperationException("Pause active tasks and try again.");
            var message = $"Restore {Path.GetFileName(path)} on next launch?\n\n" +
                $"{summary.Tasks} tasks · {summary.Ideas} ideas · {summary.Drafts} drafts · " +
                $"{summary.Images} screenshots\n\n" +
                "This replaces the board and settings, including later edits. Selkie will save a safety copy first.";
            return Dialogs.Confirm(this, message, "Review backup", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No, "Schedule restore") == MessageBoxResult.Yes;
        }
    }

    private async void CancelPending(object sender, RoutedEventArgs e) =>
        await RunAsync(_archive.Cancel, "Restore cancelled.");

    private async void Usage(object sender, RoutedEventArgs e)
    {
        try
        {
            var probe = new MachineProbe();
            await Task.Run(probe.Sample);
            await Task.Delay(TimeSpan.FromSeconds(1));
            await Task.Run(probe.Sample);
            Totals.Text = probe.Status + "\n" + await Task.Run(_board.UsageReport);
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private async void ApplyMachine(object sender, RoutedEventArgs e)
    {
        var old = _board.Workspace.Machine;
        try
        {
            var limits = new Selkie.Models.Board.MachineLimits
            {
                Workers = int.Parse(Workers.Text), DailyTokens = long.Parse(Budget.Text),
                From = int.Parse(StartHour.Text), To = int.Parse(EndHour.Text), Pressure = Pressure.IsChecked == true
            };
            limits.Validate();
            _board.Workspace.Machine = limits;
            await _board.SaveRetentionAsync(_board.Workspace.RetentionDays);
            Status.Text = "Limits saved. " + await _board.SampleAsync(null);
        }
        catch (Exception ex) { _board.Workspace.Machine = old; Status.Text = ex.Message; }
    }

    private async void ApplyRetention(object sender, RoutedEventArgs e)
    {
        var previous = _board.Workspace.BackupCount;
        try
        {
            _board.Workspace.BackupCount = Backups.SelectedIndex;
            await _board.SaveRetentionAsync(_intervals[Retention.SelectedIndex]);
            Status.Text = "Retention saved.";
        }
        catch (Exception error) { _board.Workspace.BackupCount = previous; Status.Text = error.Message; }
    }

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private void MoveWindow(object sender, MouseButtonEventArgs e) => DragMove();

    private const string FILTER = "ZIP archive|*.zip";
    private static readonly int[] _intervals = [0, 7, 30, 90, 365];
    private readonly BoardViewModel _board;
    private readonly IWorkspaceArchive _archive;
}
