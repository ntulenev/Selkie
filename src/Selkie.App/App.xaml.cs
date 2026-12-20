using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.App.ViewModels;
using Selkie.Codex;
using Selkie.Core;
using Selkie.Persistence;

namespace Selkie.App;

/// <summary>
/// Composes the desktop services and owns their lifetime.
/// </summary>
public partial class App : Application
{
    /// <inheritdoc/>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(true, @"Local\Selkie.Desktop", out var owns);
        if (!owns)
        {
            MessageBox.Show("Selkie is already running.", "Selkie");
            Shutdown();
            return;
        }
        try
        {
            var services = new ServiceCollection();
            services.AddLogging(builder => builder.AddDebug());
            services.AddOptions<StorageOptions>().Configure(o => o.FilePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Selkie", "board.db"))
                .Validate(o => Path.IsPathFullyQualified(o.FilePath)).ValidateOnStart();
            services.AddOptions<CodexOptions>().Configure(o =>
                o.Executable = Environment.GetEnvironmentVariable("SELKIE_CODEX") ?? o.Executable)
                .Validate(o => !string.IsNullOrWhiteSpace(o.Executable)).ValidateOnStart();
            services.AddSingleton<IBoardStore, SqliteStore>();
            services.AddSingleton<ICodingAgent, CodexAgent>();
            services.AddSingleton<Board>();
            services.AddSingleton<BoardViewModel>();
            services.AddSingleton<MainWindow>();
            provider = services.BuildServiceProvider();
            provider.GetRequiredService<IStartupValidator>().Validate();
            MainWindow = provider.GetRequiredService<MainWindow>();
            MainWindow.Show();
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
        if (provider != null) Task.Run(async () => await provider.DisposeAsync()).GetAwaiter().GetResult();
        instance?.Dispose();
        base.OnExit(e);
    }

    private Mutex? instance;
    private ServiceProvider? provider;
}
