using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.App.Views;
using Selkie.Presentation;

namespace Selkie.App;

/// <summary>
/// Composes the desktop services and owns their lifetime.
/// </summary>
public partial class App : Application
{
    static App()
    {
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => WindowCaption.Apply((Window)sender)));
        SmoothScroll.Register();
    }

    /// <inheritdoc/>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // A desktop test host can supply a window with isolated services before the dispatcher starts.
        if (MainWindow != null) return;
        // An early restore notice may be the only window until the board has loaded.
        var shutdownMode = ShutdownMode;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _instance = new Mutex(true, @"Local\Selkie.Desktop", out var owns);
        if (!owns)
        {
            DesktopDialogs.Notify("Selkie is already running.", "Selkie", image: MessageBoxImage.Information);
            Shutdown();
            return;
        }
        try
        {
            _provider = Composition.Build();
            _journal = _provider.GetRequiredService<IDiagnosticJournal>();
            AppDomain.CurrentDomain.UnhandledException += RecordFatal;
            DispatcherUnhandledException += RecordDispatcher;
            TaskScheduler.UnobservedTaskException += RecordTask;
            _journal.Record("App", "Starting");
            _provider.GetRequiredService<IStartupValidator>().Validate();
            var archive = _provider.GetRequiredService<IWorkspaceArchive>();
            if (archive.Pending)
            {
                try { await StartupProgress.WaitAsync(Task.Run(archive.ApplyPending), "Restoring workspace…"); }
                catch (Exception error)
                {
                    if (archive.Pending) throw;
                    DesktopDialogs.Notify(error.GetBaseException().Message, "Selkie restore failed");
                }
            }
            var boardReady = Task.Run(() => _provider.GetRequiredService<Selkie.Abstractions.IBoard>());
            var workspaceReady = Task.Run(() => _provider.GetRequiredService<IWorkspaceLibrary>());
            await StartupProgress.WaitAsync(Task.WhenAll(boardReady, workspaceReady), "Opening workspace…");
            var library = await workspaceReady;
            if (library.Data.Light)
                Resources.MergedDictionaries[0] = new ResourceDictionary
                {
                    Source = new Uri("/Selkie.App;component/Themes/Light.xaml", UriKind.Relative)
                };
            MainWindow = _provider.GetRequiredService<MainWindow>();
            MainWindow.Show();
            ShutdownMode = shutdownMode;
            if (library is WorkspaceLibrary { RecoveryFile: { } file }) ShowRecovery(file);
            _retention.Tick += async (_, _) => await PruneAsync(library);
            _retention.Start();
            _ = PruneAsync(library);
            var updates = _provider.GetRequiredService<IDesktopUpdates>();
            _tray = new DesktopTray(MainWindow, _provider.GetRequiredService<IBoardScreen>(), library, updates);
            if (library.Data.AutomaticUpdates) _ = updates.CheckAsync(interactive: false);
        }
        catch (Exception error)
        {
            _journal?.Record("Startup", "Critical", error);
            var message = error.GetBaseException().Message;
            try { DesktopDialogs.Notify(message, "Selkie startup failed"); }
            catch (Exception themeError)
            {
                _journal?.Record("Startup dialog", "Warning", themeError);
                MessageBox.Show(message, "Selkie startup failed");
            }
            Shutdown(1);
        }
    }

    private void ShowRecovery(string file)
    {
        var message = "Selkie could not load your workspace settings. Your task board is still available.\n\n" +
            $"The original settings and drafts are preserved in:\n{file}\n\n" +
            "To restore a backup, open App settings → Data & diagnostics.";
        if (new DesktopDialogs().Confirm(MainWindow, message, "Workspace recovery", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No, "Open folder") != MessageBoxResult.Yes) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                System.IO.Path.GetDirectoryName(file)!) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            DesktopDialogs.Notify(error.Message, "Open recovery folder", MainWindow);
        }
    }

    private async Task PruneAsync(IWorkspaceLibrary library)
    {
        if (library.Data.BackupCount is > 0 and var count)
        {
            try { await Task.Run(() => _provider!.GetRequiredService<IWorkspaceArchive>().Rotate(count)); }
            catch (Exception error) { _journal?.Record("Daily backup", "Warning", error); }
        }
        var days = library.Data.RetentionDays;
        if (days <= 0) return;
        try
        {
            var store = _provider!.GetRequiredService<Selkie.Abstractions.ILogRetention>();
            await Task.Run(() => store.Prune(DateTime.UtcNow.AddDays(-days)));
        }
        catch (Exception error) { _journal?.Record("Retention", "Warning", error); }
    }

    private void RecordFatal(object sender, UnhandledExceptionEventArgs args) =>
        _journal?.Record("Runtime", "Critical", args.ExceptionObject as Exception);

    private void RecordDispatcher(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs args) =>
        _journal?.Record("Dispatcher", "Critical", args.Exception);

    private void RecordTask(object? sender, UnobservedTaskExceptionEventArgs args) =>
        _journal?.Record("Task", "Error", args.Exception);

    /// <inheritdoc/>
    protected override void OnExit(ExitEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException -= RecordFatal;
        DispatcherUnhandledException -= RecordDispatcher;
        TaskScheduler.UnobservedTaskException -= RecordTask;
        _journal?.Record("App", "Exiting");
        _retention.Stop();
        _tray?.Dispose();
        if (_provider != null) Task.Run(async () => await _provider.DisposeAsync()).GetAwaiter().GetResult();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private readonly System.Windows.Threading.DispatcherTimer _retention = new()
        { Interval = TimeSpan.FromDays(1) };
    private IDiagnosticJournal? _journal;
    private DesktopTray? _tray;
    private Mutex? _instance;
    private ServiceProvider? _provider;
}
