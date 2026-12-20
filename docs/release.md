# Selkie on Windows x64

## Before upgrading

Let active tasks finish or stop them, then exit Selkie from the main window or tray. Copy the entire `%LOCALAPPDATA%\Selkie` directory to a private backup location while the app is closed. Keep your repositories and any linked worktrees. SQLite backups do not contain repository files, external attachments, pasted screenshots or the Codex thread store. Keep the `board.workspace.screenshots` folder together with `board.workspace.json` and the database. Restore it to the same location so attachment paths remain valid.

Version 1.3.0 adds a nullable workflow column to the board. Old tasks continue as standard tasks. Keep the workspace JSON in your backup because it holds the shared profile library and workflow templates. Queued tasks retain their own copy of the selected roles.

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

The packaging script installs the matching Velopack CLI under ignored build artifacts, performs a self-contained win-x64 publish and runs `--verify-package` with an isolated temporary database. This checks WPF resource loading, dependency registration, startup options and storage initialization without opening a user session. It then verifies the portable archive layout and update package hash.

For distribution, keep the setup executable, portable ZIP, full NuGet package, feed files and checksums from the same directory together. The release channel is `win`. Automatic downloads depend on a public stable release containing the matching feed and package. Developer builds have no installer-managed update channel.
