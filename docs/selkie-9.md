# A working day in Selkie 9

Use [the starter walkthrough](selkie-8.md) to create a project, or open a Git checkout. This guide follows the orders API through a local change, a run and a debugging session.

## Find where you left off

Choose **Activity** or press **Ctrl+Shift+T** on the board. Select a row to read it. Use the activity type and title search together to narrow the results.

- **Task** shows creation and the latest start and finish times available on the card. Choose **Show task** to read its conversation, inspect changes or retry. For an interrupted task, search for `Interrupted` in **Ctrl+K**. Check the checkout before restarting work.
- **Conversation** opens an idea discussion at its saved state.
- **Commit** shows the author, hash and refs. Use **Git history** and the hash for the full diff.
- **Run** records a managed service start. Open Studio to inspect the current processes.

![Activity for the Northwind example](../assets/activity.png)

Times are local. Activity shows up to 500 matches, including the latest 200 commits across branches, recent idea discussions and relevant launches from the last 200 recorded on this PC. Starts before upgrading are unavailable. The launch history retains the profile name, checkout path and timestamp. It omits command lines, environment variables and process output.

## Edit a small change

1. Press **F5** on the board to open Studio. Confirm the checkout in the top bar.
2. Select **Explorer** and type `Program.cs` in the file filter. Select the file and choose **Edit file**. Alternatively use **Ctrl+K** on the board, enter `#MapGet` and press **Ctrl+Enter** to open a matching source file.
3. Press **Ctrl+F** to find `app.Run`. Insert `app.MapGet("/health", () => new { status = "ready" });` on the preceding line. Use **Ctrl+G**, enter a line number and press **Enter** to return to a specific location.
4. Save with **Ctrl+S** and close the editor. Review the diff before committing.

![Editing an endpoint with line numbers and syntax highlighting](../assets/source-editor.png)

The editor supports existing UTF-8 files up to 1 MiB. Syntax highlighting depends on the extension. It preserves the UTF-8 byte order mark if present. If an agent or another editor changes the file, the save is refused. Copy any edits you want to keep, then use **Reload** and reapply them to the new version.

## Keep the workspace simple

In Studio choose **Tools → Focus mode** or press **Ctrl+Shift+F** for Run, Preview, Feedback and Explorer. Repeat to restore the full set of tabs. The preference is saved locally. Opening the results of a run with browser checks can temporarily reveal the full set.

| Shortcut in Studio | Action |
| --- | --- |
| Ctrl+1 through Ctrl+9 | Select a visible tab by position |
| Ctrl+J | Toggle coding chat. In narrow windows it uses the full work area |
| Esc | Leave fullscreen preview, hide coding chat or close Studio, in that order |
| Ctrl+Shift+F5 | Review and launch the prototype |

## Start a web prototype

Choose **Tools → Launch prototype…** or **Services → Launch prototype…**. Review the checkout, commands, URLs and any credential variable names. Restore commands can install packages and execute project scripts. Confirm only for a trusted checkout.

Selkie uses the saved environment group. If none exists, it proposes profiles from the language components and optional Compose file. Confirming saves the suggestions. Check **Run → Environment and stop command** to adjust ports, credentials and dependencies. For command-line tools use **Run** directly.

Selkie restores dependencies, starts the services in order and checks configured TCP ports. It opens the last preview-enabled URL, falling back to the last configured URL. If startup fails, it attempts to stop only services it just started. A listening port does not guarantee that migrations have completed. Confirm the response using **HTTP & MCP** or **Preview**. For the sample API, append `/health` to the local URL and look for `ready`.

## Reproduce a browser failure

Open **Checks**. Try the following against the health endpoint.

    exists body
    text waiting

The second check should fail because the endpoint reports `ready`. The results can include recognized service errors from the checkout. Choose **Replay failure…** and review the original URL and steps. Replay reloads the URL and captures new evidence. It leaves edits to the scenario text intact. Clicks and form actions may change data again. Use disposable test data.

Change `waiting` to `ready` and select **Run checks**. Use **Review with AI** to prepare a draft if you need help. Review the screenshot and text for secrets before sending. The last failing steps stay in memory until you change checkout or close Studio.

## Clean build output

From the board, open **Ctrl+K → Local storage and shortcuts → Scan outputs**. The scan looks for ignored `bin` and `obj` folders next to discovered .NET project files in the main checkout. It skips linked contents and directories containing tracked files. Discovery is bounded, so the list can be incomplete in a very large repository.

Stop builds and services first. Select one directory, choose **Recycle selected…** and verify the full path. The scan is checked again for changes. Windows can remove files permanently if the Recycle Bin is unavailable. Rebuild normally to restore dependencies. Use Git review to retire a clean, integrated worktree.

For the Selkie repository itself, [Clean.ps1](../build/Clean.ps1) previews all solution build directories. Run `./build/Clean.ps1 -Apply` from PowerShell 7 when you intend to delete those outputs.
