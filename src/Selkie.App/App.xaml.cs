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
            MessageBox.Show(error.GetBaseException().Message, "Selkie startup failed");
            Shutdown(1);
        }
    }

    /// <inheritdoc/>
    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        if (_provider != null) Task.Run(async () => await _provider.DisposeAsync()).GetAwaiter().GetResult();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private DesktopTray? _tray;
    private Mutex? _instance;
    private ServiceProvider? _provider;
}
