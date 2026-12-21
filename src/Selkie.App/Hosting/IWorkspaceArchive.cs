namespace Selkie.App.Hosting;

/// <summary>
/// Exports local data and stages a checked restore for the next exclusive startup.
/// </summary>
internal interface IWorkspaceArchive
{
    /// <summary>
    /// Writes a validated workspace snapshot.
    /// </summary>
    /// <param name="path">
    /// New destination ZIP file.
    /// </param>
    void Backup(string path);

    /// <summary>
    /// Checks an archive before scheduling a restore.
    /// </summary>
    /// <param name="path">
    /// Candidate workspace archive.
    /// </param>
    /// <param name="confirm">
    /// Authorizes replacement after reviewing the validated copy.
    /// </param>
    bool Stage(string path, Func<RestorePreview, bool> confirm);

    /// <summary>
    /// Cancels a scheduled restore.
    /// </summary>
    void Cancel();

    /// <summary>
    /// Rechecks and applies the pending archive before opening the board.
    /// </summary>
    void ApplyPending();

    /// <summary>
    /// Creates a diagnostics-only archive.
    /// </summary>
    /// <param name="path">
    /// New destination ZIP file.
    /// </param>
    void ExportDiagnostics(string path);

    /// <summary>
    /// Rotates daily snapshots in the managed local directory.
    /// </summary>
    /// <param name="keep">
    /// Number of automatic archives to keep.
    /// </param>
    void Rotate(int keep);

    bool Pending { get; }
}
