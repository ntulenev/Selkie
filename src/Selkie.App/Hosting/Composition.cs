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
        services.AddSingleton<IDiagnosticJournal, DiagnosticJournal>();
        services.AddSingleton<ILoggerProvider>(p => p.GetRequiredService<IDiagnosticJournal>());
        services.AddOptions<StorageOptions>().Configure(o => o.FilePath = databasePath)
            .Validate(o => Path.IsPathFullyQualified(o.FilePath)).ValidateOnStart();
        services.AddOptions<CodexOptions>().Configure(o =>
            o.Executable = Environment.GetEnvironmentVariable(CODEX_EXECUTABLE) ?? o.Executable)
            .Validate(o => !string.IsNullOrWhiteSpace(o.Executable)).ValidateOnStart();
        services.AddSingleton<IEnvironmentProbe>(p => new LocalEnvironment(p.GetRequiredService<IOptions<CodexOptions>>()));
        services.AddSingleton<IWorkspaceArchive, WorkspaceArchive>();
        services.AddSingleton<SqliteStore>();
        services.AddSingleton<IBoardStore>(p => p.GetRequiredService<SqliteStore>());
        services.AddSingleton<ILogRetention>(p => p.GetRequiredService<SqliteStore>());
        services.AddSingleton<CodexAgent>();
        services.AddSingleton<ICodingAgent>(p => p.GetRequiredService<CodexAgent>());
        services.AddSingleton<IModelCatalog>(p => p.GetRequiredService<CodexAgent>());
        services.AddSingleton<StackVerifier>();
        services.AddSingleton<IVerifier, AcceptanceVerifier>();
        services.AddSingleton<ICheckProvider>(p => p.GetRequiredService<IVerifier>());
        services.AddSingleton<IPullRequestProvider, PullRequests>();
        services.AddSingleton<ICredentialStore, WindowsCredentials>();
        services.AddSingleton<GitWorkspace>();
        services.AddSingleton<IGitWorkspace>(p => p.GetRequiredService<GitWorkspace>());
        services.AddSingleton<IGitHistory>(p => p.GetRequiredService<GitWorkspace>());
        services.AddSingleton<IRepositoryProbe, GitRepositoryProbe>();
        services.AddSingleton<IAttemptExecution, AttemptExecution>();
        services.AddSingleton<IAutomaticDelivery, AutomaticDelivery>();
        services.AddSingleton<IAgentResponses, AgentResponses>();
        services.AddSingleton<IBoard, Board>();
        services.AddSingleton<IBoardQueries>(p => p.GetRequiredService<IBoard>());
        services.AddSingleton<IProjectCommands>(p => p.GetRequiredService<IBoard>());
        services.AddSingleton<ITaskCommands>(p => p.GetRequiredService<IBoard>());
        services.AddSingleton<IScheduling>(p => p.GetRequiredService<IBoard>());
        services.AddSingleton<IProjectMemory>(p => p.GetRequiredService<IBoard>());
        services.AddSingleton<IIdeaPlanning>(p => p.GetRequiredService<IBoard>());
        services.AddSingleton<IRepositoryOperations>(p => p.GetRequiredService<IBoard>());
        services.AddSingleton<IDesktopActions, DesktopActions>();
        services.AddSingleton<IAttachmentStore, AttachmentStore>();
        services.AddSingleton<IWorkspaceLibrary>(p =>
        {
            var library = new WorkspaceLibrary(p.GetRequiredService<IOptions<StorageOptions>>(),
                p.GetRequiredService<IAttachmentStore>());
            library.WriteFailed += p.GetRequiredService<IDesktopActions>().ReportError;
            return library;
        });
        services.AddSingleton<IBoardWorker, BoardWorker>();
        services.AddSingleton<IBoardScreen, BoardViewModel>();
        services.AddSingleton<IDesktopUpdates, DesktopUpdates>();
        services.AddSingleton<ILocalRunFactory, LocalRunFactory>();
        services.AddSingleton<IRunSession, RunSession>();
        services.AddSingleton(p => new MainWindow(p.GetRequiredService<IBoardScreen>(),
            p.GetRequiredService<IRunSession>())
        {
            HistoryReader = p.GetRequiredService<IGitHistory>(),
            Probe = p.GetRequiredService<IEnvironmentProbe>(),
            Archive = p.GetRequiredService<IWorkspaceArchive>()
        });
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true, ValidateOnBuild = true
        });
    }

    private const string CODEX_EXECUTABLE = "SELKIE_CODEX";
}
