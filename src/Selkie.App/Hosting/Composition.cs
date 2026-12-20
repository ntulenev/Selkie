using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Presentation;
using Selkie.Presentation.ViewModels;
using Selkie.Codex;
using Selkie.Core;
using Selkie.Persistence;

namespace Selkie.App.Hosting;

/// <summary>
/// Owns desktop registrations and the boundary for environment configuration.
/// </summary>
internal static class Composition
{
    internal static ServiceProvider Build() => Build(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Selkie", "board.db"));

    internal static ServiceProvider Build(string databasePath)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddDebug());
        services.AddSingleton<DiagnosticJournal>();
        services.AddSingleton<ILoggerProvider>(p => p.GetRequiredService<DiagnosticJournal>());
        services.AddOptions<StorageOptions>().Configure(o => o.FilePath = databasePath)
            .Validate(o => Path.IsPathFullyQualified(o.FilePath)).ValidateOnStart();
        services.AddOptions<CodexOptions>().Configure(o =>
            o.Executable = Environment.GetEnvironmentVariable(CODEX_EXECUTABLE) ?? o.Executable)
            .Validate(o => !string.IsNullOrWhiteSpace(o.Executable)).ValidateOnStart();
        services.AddSingleton<IBoardStore, SqliteStore>();
        services.AddSingleton<ICodingAgent, CodexAgent>();
        services.AddSingleton<IModelCatalog, CodexAgent>();
        services.AddSingleton<IVerifier, DotNetVerifier>();
        services.AddSingleton<IGitWorkspace, GitWorkspace>();
        services.AddSingleton<IRepositoryProbe, GitRepositoryProbe>();
        services.AddSingleton<IBoard, Board>();
        services.AddSingleton<IDesktopActions, DesktopActions>();
        services.AddSingleton<IWorkspaceLibrary, WorkspaceLibrary>();
        services.AddSingleton<IBoardWorker, BoardWorker>();
        services.AddSingleton<IBoardScreen, BoardViewModel>();
        services.AddSingleton<DesktopUpdates>();
        services.AddSingleton<MainWindow>();
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true, ValidateOnBuild = true
        });
    }

    private const string CODEX_EXECUTABLE = "SELKIE_CODEX";
}
