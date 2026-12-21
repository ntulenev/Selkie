# Selkie 6.0 on one Windows machine

This walkthrough builds on the [four-task currency lab](developer-guide.md). It works with a local Git checkout. Codex still uses your configured provider. The board, profiles and evidence stay on your machine unless you deliberately send context or publish something.

## Prepare a first run

1. Close older copies and [back up the board](release.md#before-upgrading). Start Selkie and choose your currency repository. **Home** lists work across projects. **Develop** returns to the current board.
2. Open **Settings → App settings → Data & diagnostics**. Choose the backup count under retention and apply it. On startup and daily, Selkie saves one workspace ZIP per UTC date under the board's **Daily** folder. Zero turns rotation off. Manual backups outside that folder are independent. Back up your code and databases separately.
3. Expand **Machine limits and reported tokens**. For a first run use one worker, equal start and end hours, and a daily threshold that fits your account. Hours use the local clock. A window of 22 through 6 permits new automatic starts from 22:00 until 06:00. Selkie must be open, awake and scheduling enabled.
4. Pressure control samples CPU, managed runtime memory load and the local application data volume. A 90% load or less than 2 GiB free holds automatic starts. Hover over the version for details. The worker cap includes manual starts. Time, pressure and daily limits let existing attempts finish. Usage includes incremental task reports saved since upgrading and excludes unreported activity, planning and deleted history. Treat it as an estimate.

## Turn requirements into cards

Press **Ctrl+Shift+C**. Project chat opens a saved architect discussion titled **Project chat**. Renaming it lets you start a fresh chat. Try the following request.

> Extend the currency MCP server with a get_latest tool. Return the rates and publication date from the existing snapshot. Keep the last working snapshot when the source times out. Test both outcomes and include a local example request.

Drop files on the message box or paste a screenshot. **Context** can insert the selected task, current commit, clipboard text, or recent test and delivery notes. Read and redact the draft before sending it. **Fork conversation** starts a separate draft from up to six recent messages. **Turn last message into a card** adds a proposed task. Review its title, description and acceptance criteria before creation.

Under **Memory → Personal library**, save a note such as “Use IOptions for service settings and validate on startup.” Choose **Add to standards** to copy it into this project's draft. Check **Context preview** before saving. Paths in backticks, such as `src/Rates/Program.cs`, are checked for missing files. The C# index caches signatures by content and ranks likely files for the goal. It does not evaluate the solution or follow runtime dependencies.

## Approve a run

Use **Generate implementation plan**, review dependencies, then choose **Stage and run plan**. Under **Plan** or **Ctrl+Shift+R**, expand **Dependencies and shared files**. Explicitly naming the same source filename in two cards serializes them. This heuristic can miss implicit dependencies or match same-named files in separate directories. Set important prerequisites yourself.

Choose a [run mode](selkie-5.md#run-only-the-plan-you-approved), token limit and **Run selected**. The account reset timer and existing review policy still apply. Use isolated worktrees for parallel changes. Pause to finish active work, or stop to request cancellation. **Resume last run** restores the last scope and budget. Inspect the retry list, particularly Full access cards, and check partial edits before confirming. The list includes interrupted attempts and selected transient technical failures. Other blockers still need review. A new **Run selected** starts a fresh allowance. An exhausted session cannot resume. You can inspect 64 recent transitions and summaries of 20 earlier runs. **Copy report** includes task summaries and recent verification events.

## Run and test the service

1. Choose **Run** or **F5**. Select the checkout. Review detected project and launch settings profiles. A .NET Aspire AppHost can run through its project profile. A Compose profile runs the foreground stack. Solution profiles build the solution.
2. Open **Environment and stop command**. For an ASP.NET Core app, set a loopback URL and match it in the application configuration. **Choose free port** suggests a currently available port and sets ASPNETCORE_URLS. Launch profiles may override it. Save a named profile with **Include in environment** enabled. Add prerequisite profile names separated by commas under **Start after**.
3. For a secret, enter its environment variable name and use **Store secret**. Save the profile. Credential Manager associates the value with the checkout, profile name and variable name. Use **Forget secret** before renaming a profile. Only the launch process receives it. Commands, plain environment text, request bodies and logs can still reveal secrets.
4. Open **Services** and choose **Start environment**. Inspect commands before approving. Selkie checks explicit ports, waits for TCP readiness at configured URLs and shows combined output. Without a URL it checks process startup only. **Restart failed** retries missing or failed services. Stop the environment before asking verification to start its own copy.
5. In **HTTP & MCP**, set **MCP call**, enter `http://localhost:5077/mcp` or your actual lab URL and choose `get_rate`. Supply `{"from":"USD","to":"GBP"}` and an expected substring from a known good response. Choose a stable field name instead of today's rate. Save the request by name. Repeat for the new tool after it exists.
6. Select **Start services for tests** and **Test saved assertions**. Review the saved commands and requests. Selkie starts the selected environment, checks every named assertion and stops its processes in reverse order. To use an already running service, clear that option. The checks require a successful HTTP response or MCP result and a case-sensitive substring. One-time bearer tokens are excluded.
7. For a web prototype, enter a local **Run** URL and edit the steps in **Checks**. Select **Include browser scenario** under **HTTP & MCP** to run those steps after the requests or by themselves. Check the URL and form operations in the approval prompt. The browser checks stay on the approved origin for top-level navigation. A page may still load external resources. Selkie writes the final image under `%LOCALAPPDATA%\Selkie\Evidence` and logs the path. Review and remove these images when no longer needed. They can contain sensitive data and are separate from workspace backups.
8. For repeat verification enable **dotnet test** in the trusted project. **Arm for dotnet test** pins the exact commands and requests for this checkout until disarmed or the app closes. Changes to saved profiles require rearming. Worktrees have different paths. The suite also runs if other verified operations run tests on that checkout. Use disposable data because calls can write. The existing bounded correction policy can retry failed assertions. Review the **Tests** entries in the task log.

## Inspect the result

- **Checks** runs [browser scenarios](../README.md#browser-acceptance-checks) and reports uncaught browser exceptions. The Windows UI Automation probe checks whether a control with a known AutomationId is visible inside a running process's main window. Supply its process ID. It does not click or type.
- Use **Feedback → Set baseline** before changing a view. Compare another capture at the same size for a count of changed pixels. The comparison skips counting above 8.5 million pixels. Screenshots remain available for an explicit feedback draft.
- Use **Review** for Git history. With scheduling paused and a clean checkout, enter two full commit IDs under **Git checkpoints** and choose **Test together**. Selkie merges both into a new integration worktree starting at the reviewed HEAD and runs build and test commands there. The branch and worktree remain for inspection, including after conflicts. **Ask architect** prepares a draft with the result. Inspect the isolated branch before merging or cleaning it up.
- Press **Ctrl+K**, type `#RateSnapshot` and press **Ctrl+Enter** to search supported source files in the current project. Search reads up to 1,200 files and returns at most 60 filenames. Without the prefix, Ctrl+Enter searches task history. Use the same palette to save or restore a Develop, Review or Focus layout. **Float selected task log** opens a movable reader that follows board selection on another monitor.

See [local release and recovery](release.md) for packaging and restoration. No push is required for this workflow.
