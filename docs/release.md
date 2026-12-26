# Selkie on Windows x64

## Before upgrading

Let active tasks finish or stop them, then exit Selkie from the main window or tray. Copy the entire `%LOCALAPPDATA%\Selkie` directory to a private backup location while the app is closed. Keep your repositories and any linked worktrees. SQLite backups do not contain repository files, external attachments, pasted screenshots or the Codex thread store. Keep the `board.workspace.screenshots` folder together with `board.workspace.json` and the database. Restore it to the same location so attachment paths remain valid.

### Updating to 10.9.8

Versions 10.0.3 through 10.9.8 keep schema 7 and the existing workspace format. Escape now keeps task drafts. Use **Discard draft…** to remove one. In Ideas, the default **Prepare selected run** lets you review the selected tasks before starting. Check the scheduling effect before you confirm.

If automatic delivery pauses after verification, inspect the merged branch and any local changes before resuming the project. Selkie keeps the task worktree. For a file replaced by a directory or the reverse, review and commit the replacement directly in Git.

If a task changes or is deleted while its editor is open, Selkie keeps the text in the editor and rejects the outdated save. For a changed task, keep the draft and reopen it. Review the current title and priority, then hover over the title to read the saved description. Confirm replacement before saving the draft over the current task, or discard the draft to keep the current task. Drafts from before 10.7.1 also require review. A completed plan remains in session history. **Stop** in the plan monitor cancels only workers owned by that plan. Use the task's own stop control for a manual run started after pausing.

Command history from 10.4.0 migrates to stable identifiers the next time you invoke a palette action. Existing workflow YAML and JSON files remain supported.

At narrow widths, choose a board stage above the cards. The project list reopens from the top left. Use **Run app** for the local prototype or **Start task** for the selected coding task.

Version 10.4.0 adds local history for up to 12 task identifiers and 12 command names in the workspace preferences. Existing task drafts open in the full editor even if you choose Quick task. Web links in formatted replies ask for confirmation before opening in your browser.

Since 10.2.1, review the HTTP body or MCP arguments in the confirmation before sending. In 10.3.0, **Cancel checks** skips the remaining browser steps. Use **Stop** in Run when you want to stop the service too. Check the selection and Full access grants in **Run plan** before starting a batch. Existing permissions are preserved.

### Updating within 10.0.x

These patches keep SQLite schema 7 and the 10.0.0 workspace format. Starting with 10.0.1, Selkie rejects backups with incomplete review notes before showing a preview. An existing scheduled restore stays in place if a new backup fails validation. If startup reports damaged settings, keep the preserved file and use a known good backup.

### Upgrading from 9.7.1 to 10.0.0

Selkie 10 keeps SQLite schema 7 and existing permissions. It adds a review draft section to the workspace settings. A draft can contain unsent text and local screenshots. Keep backups private. If you need to return to 9.7.1, restore a complete pre-upgrade backup first. Older versions can reject the new settings format.

If workspace settings fail validation, the startup notice shows the preserved file ending in `.invalid`. Choose **Open folder** to locate it. The SQLite board is separate. To restore a trusted backup, pause scheduling, finish active tasks, then open **App settings → Data & diagnostics**. Select a backup and check the counts before choosing **Schedule restore**. Cancelling leaves any previous schedule unchanged. On the next launch Selkie makes a safety copy before applying a scheduled restore.

### Upgrading from 9.7.0 to 9.7.1

This update keeps SQLite schema 7 and all saved permissions. Select **Grant full access** or **Revoke full access** to confirm a change. **Cancel** is selected by default. Press Esc to dismiss the prompt or Ctrl+C to copy its text.

### Upgrading from 9.6.0 to 9.7.0

Selkie keeps SQLite schema 7 and existing task permissions. To review saved grants across projects, open **Home** and look under **Full access grants**. Open a card and use **Summary** to change its access. Stop active tasks before changing their permissions.

The idea architect remains read-only. Choose access for implementation tasks when reviewing a plan. Reopening a draft or generating a replacement plan clears pending grants.

### Upgrading from 9.3.0 to 9.6.0

This release keeps SQLite schema 7. A failed automatic launch pauses scheduling and leaves the saved task on the board. Check available disk space and access to the board directory before restarting the scheduler. **Stop all** includes services whose launcher has already exited when a stop command is still pending. If a stop command fails, check the service and retry before exiting.

### Upgrading from 9.0.0 to 9.3.0

Selkie creates a timestamped database backup before upgrading an existing schema 6 board to schema 7. It copies surviving usage events into a separate accounting table. Deleting a task or pruning its logs keeps its charges. Usage removed before migration cannot be reconstructed. To downgrade, exit Selkie and restore the entire pre-upgrade workspace. A 9.0.0 build cannot open schema 7.

Startup applies a staged restore under the single-instance lock. Keep the pending ZIP and its adjacent `.rollback` file together if the machine stops during restore. On the next start Selkie restores the previous pair of settings and database files before retrying an uncommitted import. If the import had committed, it finishes keeping the safety ZIP. If recovery cannot finish, startup stops. Check free space and access to the board directory before retrying. Keep the `before-restore-*.zip` safety copy until you have checked your projects and drafts.

### Earlier versions

Version 9 adds the Studio focus preference and up to 200 local launch records to the workspace JSON. Each record contains the checkout path, service profile name and start time. Older versions can discard those fields on save. Save open edits before upgrading. Back up your source separately from the Selkie workspace.

Versions 6.0.0 through 9.0.0 keep SQLite schema 6. In 8.0.0, back up the workspace JSON for personal starter templates, quick keys and recent selections. Back up development databases separately. Temporary table snapshots and shell transcripts only live in the open window. Session counters are saved in project policy and usage events. The workspace holds machine limits, personal notes, pane layouts and service settings. Automatic approvals are session-only. Credential Manager entries remain on the host. The optional last plan is stored in project policy and saved HTTP requests are in the workspace JSON. Older versions can discard these fields on save. Keep a backup before downgrading. Git checkpoints are local repository refs outside the backup. Git history uses local Git with support for `git log --since-as-filter` for UTC date searches. Search results and preview pages are temporary. No history index or database migration is needed.

Versions 7 through 9 store language profiles and commands in project policy. Existing projects start with .NET. Older versions can discard profiles when saving. Treat restored profiles as executable code and review them before enabling checks or starting tasks. Keep secrets out of commands.

Drafts from before 4.3.1 have no record of a cleared Full access checkbox. Check the setting before saving those drafts. New drafts can record a pending revocation. Only saving the task changes its permissions.

Since 4.3.0, a plan with invalid JSON, duplicate fields or a missing task title must be regenerated. Reviewers must return a boolean decision and a nonempty summary.

Version 4.2.1 checks the saved board, idea history and prerequisites before export and restore. Every referenced managed screenshot must be present and match its recorded digest. If export fails, recover the original image or remove its references. A valid incoming backup can supply a missing image for the safety copy when the digest matches. Conflicting local images are never overwritten. External files remain outside the archive. If the current board is damaged and cannot be backed up, automatic replacement stops. Close Selkie and preserve the entire data directory before following the [recovery instructions](#recover).

Version 4.2 keeps schema 6 and the existing GUID encoding. Missing preferences from earlier releases use defaults. An invalid workspace in a ZIP prevents the restore from being staged or applied. Back up the workspace file as well as the database. Profiles, environment values, templates and scenarios are stored locally in plain text. Review these settings after restoring a backup. Automatic launch approvals expire when Selkie exits. Stop managed services before switching builds.

Version 3.4 upgrades the board to SQLite schema 6. The migration adds an optional summary override to each task and keeps existing notes and final results. The complete workspace backup includes architecture, decisions and annotations. To roll back to 3.3, exit Selkie and restore the matching pre-upgrade backup. A 3.3 build cannot read schema 6. Summary sharing starts off.

Version 3.1 upgrades the board to SQLite schema 5 for project ideas. Selkie takes a database backup during migration. Keep a separate copy of the complete workspace before upgrading. To return to 3.0, exit Selkie and restore the matching pre-upgrade copy. Older builds cannot open a schema 5 board. Idea discussions and draft plans can contain sensitive project details. Treat backups as private.

Version 3.0 uses schema 4, introduced in 2.2. The upgrade adds a roadmap path, initially empty. Back up before opening an older board in this version. Restore your matching pre-upgrade backup before returning to an older schema. The embedded preview requires the Windows WebView2 Runtime. Node 24 is optional for the standalone local bridge.

From v1.7.0 the database uses schema version 3 for project execution policies. A v1.5.0 or v1.6.0 installation cannot read that newer schema. Before upgrading to 2.0, use **App settings → Data & diagnostics → Create backup** and keep your older version's copy separately. If rolling back, restore a backup from the matching version.

Version 1.3.0 adds a nullable workflow column to the board. Old tasks continue as standard tasks. Keep the workspace JSON in your backup because it holds the shared profile library and workflow templates. Queued tasks retain their own copy of the selected roles.

## Restore a workspace ZIP

Save open task and idea drafts first. New backups include managed clipboard images referenced by the saved workspace, tasks and idea history. A removed image can still be present when another saved message refers to it. Earlier archives retain their original contents.

1. In **App settings → Data & diagnostics**, choose **Create backup**. Use a new filename and store the ZIP privately. The archive is unencrypted and can contain source text, prompts, attachments and approval history. Back up repositories, worktrees, external files and the Codex session store separately.
2. Pause scheduling and finish or stop active work. Choose **Restore on next launch** and select a trusted Selkie backup for the same Windows profile and storage paths. Confirm only if replacing current settings and board history is acceptable. Selkie checks both the incoming archive and the current data needed for a safety backup. A failed check leaves any earlier scheduled restore in place. **Cancel restore** removes the pending copy before exit.
3. Exit completely, including the tray, then launch Selkie again. Startup validates the archive, saves a `before-restore-*.zip` safety copy in the data directory and applies the replacement. Changes since the backup will leave the board. Git files remain untouched. Review local diffs and attachment paths before resuming.
4. If validation fails, keep the original archive. Check the error and export diagnostics from **Data & diagnostics**. A failed startup restore can leave a file ending in `.failed`. Use a known good backup or the safety copy. A standalone SQLite migration backup cannot be imported through this ZIP dialog.

The archive limit is 4 GiB uncompressed. The optional retention settings apply at startup and daily. Choose **Keep all logs** to turn cleanup off. Exported diagnostics include version, timing, event categories, exception types and method names. Review the export before sharing it.

## Install

1. Check that the installer or ZIP came from the expected build. Compare its digest with the corresponding line in `SHA256SUMS.txt` using `Get-FileHash -Algorithm SHA256 .\Selkie-win-Setup.exe` or the ZIP filename. A matching digest checks file integrity. The packages are unsigned.
2. Run the setup executable or extract the portable ZIP and open the top-level `Selkie.exe`. The app includes the .NET runtime. Git for Windows and a signed-in Codex CLI must be available separately. Install the SDK if you enable local .NET verification.
3. For optional GitHub integration, install GitHub CLI, sign in with `gh auth login` and configure the project's GitHub.com origin. Local worktree review and merging require only Git.
4. Start with a trusted repository, confirm the selected project and permission defaults, then start the scheduler. The scheduler always starts paused.

## Updates

The tray command checks GitHub for newer stable releases. The optional automatic setting downloads them at startup. Updates apply the next time the packaged app starts. A failed check leaves the current version usable. Unpack a portable build into a new directory when replacing it manually.

## Recover

1. Close all copies of Selkie. Preserve the current data directory in a separate location first.
2. Restore the complete backup taken with the app closed. Alternatively, restore the selected timestamped SQLite backup as `board.db` in a fresh data directory. Keep old journal, WAL and SHM files separate from the restored database.
3. Restore a compatible `board.workspace.json` if needed. If the file contains malformed JSON, Selkie preserves it as a file ending in `.invalid` and starts with default preferences.
4. Launch the matching application version. Inspect interrupted tasks and any local Git changes before retrying. Do not mix a newer database with an older app.
5. For isolated tasks, use `git worktree list` in the project root to locate the linked directory. An existing task expects its original branch and directory. Restore those before retrying. When you removed a clean merged worktree through Selkie, retrying can reattach its retained branch. Keep branch refs for prerequisites until dependent tasks finish. To keep prerequisite changes available for subsequent tasks, merge them before marking the prerequisite done.

## Reproduce the packages

Run from the root of the tagged checkout in PowerShell 7 with the .NET 10 SDK and Git installed.

```powershell
dotnet restore Selkie.slnx
dotnet build Selkie.slnx -c Release -m:1 --no-restore
dotnet test Selkie.slnx -c Release -m:1 --no-build
./build/Verify-Rules.ps1
./build/Package-Windows.ps1
```

Before tagging a release, run `./build/Test-Coverage.ps1` on a Windows desktop with Python 3 and WebView2. Check the combined HTML report and both TRX results in the printed directory. The script runs the Release build and the test suite with browser and stress checks enabled. Live Codex calls remain opt-in for separate runs.

The packaging script installs the matching Velopack CLI under ignored build artifacts, performs a self-contained win-x64 publish and runs `--verify-package` with an isolated temporary database. This checks WPF resource loading, dependency registration, startup options and storage initialization without opening a user session. It then verifies the portable archive layout and update package hash.

For distribution, keep the setup executable, portable ZIP, full NuGet package, feed files and checksums from the same directory together. The release channel is `win`. Automatic downloads depend on a public stable release containing the matching feed and package. Developer builds have no installer-managed update channel.

After verification and checksum generation, packaging removes only its own temporary directory under `artifacts/publish`. Failed runs leave it available for investigation. Use `./build/Clean.ps1 -Mode Artifacts` to preview leftover build and test outputs. Use `-Mode Deep` to include older release packages and downloaded tools. Review the preview before adding `-Apply`. Run `./build/Test-Clean.ps1` to check cleanup behavior in a disposable checkout.

## Repeat the local checks

Run `dotnet test Selkie.slnx -c Release` first. The regular suite includes a 100,000-entry SQLite paging check, recovery after interruption and the desktop workflow. Two account-dependent Codex checks are optional.

For additional release checks, set the relevant environment variable in a temporary PowerShell session before running the tests.

| Variable | What it exercises |
| --- | --- |
| `SELKIE_SESSION_STRESS=1` | Run 30 local PowerShell processes in sequence and verify the completed-session count and output limits. |
| `SELKIE_BROWSER_TEST=1` | Run the disposable local Python HTTP server, launch and restore steps, WebView2 checks and failure replay. |
| `SELKIE_PROFILE_SMOKE=1` | Build and test the seven generated projects using locally installed toolchains. Restores can download dependencies. |
| `SELKIE_SCREENSHOTS` | Write PNG captures of sample screens into the named output directory. |

For a separate hands-on session, set `$env:SELKIE_UI_LAB='1'` and run `dotnet test tests/Selkie.Desktop.Tests -c Release --filter FullyQualifiedName~RendersBoardAndExercisesBoundActions`. This replaces that automated walkthrough with an interactive sample board hosted by the test runner. Close the window within 15 minutes. Its temporary database and checkout are removed on exit. Only use sample data. Service commands still run on the host. Clear the variable before returning to automated testing.
