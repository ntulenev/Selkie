using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Selkie.App.Hosting;
using Selkie.Presentation;

namespace Selkie.App;

/// <summary>
/// Composes the desktop services and owns their lifetime.
/// </summary>
public partial class App : Application
{
    /// <inheritdoc/>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // A desktop test host can supply a window with isolated services before the dispatcher starts.
        if (MainWindow != null) return;
        _instance = new Mutex(true, @"Local\Selkie.Desktop", out var owns);
        if (!owns)
        {
            MessageBox.Show("Selkie is already running.", "Selkie");
            Shutdown();
            return;
        }
        try
        {
            _provider = Composition.Build();
            _journal = _provider.GetRequiredService<DiagnosticJournal>();
            AppDomain.CurrentDomain.UnhandledException += RecordFatal;
            DispatcherUnhandledException += RecordDispatcher;
            TaskScheduler.UnobservedTaskException += RecordTask;
            _journal.Record("App", "Starting");
            _provider.GetRequiredService<IStartupValidator>().Validate();
            await Task.Run(() => _provider.GetRequiredService<Selkie.Abstractions.IBoard>());
            MainWindow = _provider.GetRequiredService<MainWindow>();
            MainWindow.Show();
            var library = _provider.GetRequiredService<IWorkspaceLibrary>();
            var updates = _provider.GetRequiredService<DesktopUpdates>();
            _tray = new DesktopTray(MainWindow, _provider.GetRequiredService<IBoardScreen>(), library, updates);
            if (library.Data.AutomaticUpdates) _ = updates.CheckAsync(interactive: false);
        }
        catch (Exception error)
        {
            _journal?.Record("Startup", "Critical", error);
            MessageBox.Show(error.GetBaseException().Message, "Selkie startup failed");
            Shutdown(1);
        }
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
        _tray?.Dispose();
        if (_provider != null) Task.Run(async () => await _provider.DisposeAsync()).GetAwaiter().GetResult();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private DiagnosticJournal? _journal;
    private DesktopTray? _tray;
    private Mutex? _instance;
    private ServiceProvider? _provider;
}
