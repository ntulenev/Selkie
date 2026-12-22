using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Selkie.Abstractions;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Opens the workspace after pending restores and drains maintenance before releasing desktop services.
/// </summary>
/// <param name="services">
/// Desktop service provider owned by this application instance.
/// </param>
internal sealed class DesktopLifetime(ServiceProvider services) : IAsyncDisposable
{
    internal async Task<IWorkspaceLibrary> OpenAsync(Func<Task, string, Task> progress, Action<string> warn)
    {
        services.GetRequiredService<IStartupValidator>().Validate();
        var archive = services.GetRequiredService<IWorkspaceArchive>();
        if (archive.Pending)
        {
            try { await progress(Task.Run(archive.ApplyPending), "Restoring workspace…"); }
            catch (Exception error) when (!archive.Pending)
            {
                warn(error.GetBaseException().Message);
            }
        }

        // Neither the store nor the workspace writer may open files before restore completes.
        var board = Task.Run(services.GetRequiredService<IBoard>);
        var workspace = Task.Run(services.GetRequiredService<IWorkspaceLibrary>);
        await progress(Task.WhenAll(board, workspace), "Opening workspace…");
        return await workspace;
    }

    internal Task MaintainAsync(WorkspaceData settings)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_closing, this);
            if (!_maintenance.IsCompleted) return _maintenance;
            var backups = settings.BackupCount;
            var days = settings.RetentionDays;
            if (backups <= 0 && days <= 0) return Task.CompletedTask;
            // Keep the worker independent of the WPF dispatcher during synchronous application exit.
            return _maintenance = Task.Run(() => Maintain(backups, days));
        }
    }

    private void Maintain(int backups, int days)
    {
        var journal = services.GetRequiredService<IDiagnosticJournal>();
        if (backups > 0)
        {
            try { services.GetRequiredService<IWorkspaceArchive>().Rotate(backups); }
            catch (Exception error) { journal.Record("Daily backup", "Warning", error); }
        }
        if (days <= 0) return;
        try { services.GetRequiredService<ILogRetention>().Prune(DateTime.UtcNow.AddDays(-days)); }
        catch (Exception error) { journal.Record("Retention", "Warning", error); }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Task pending;
        lock (_gate)
        {
            _closing = true;
            pending = _maintenance;
        }
        try { await pending.ConfigureAwait(false); }
        finally { await services.DisposeAsync().ConfigureAwait(false); }
    }

    private readonly object _gate = new();
    private Task _maintenance = Task.CompletedTask;
    private bool _closing;
}
