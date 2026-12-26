# Changelog

## 10.9.8

- Keep unchecked paths out of selective Git commits. Staged deletions and renames now work, and ambiguous file and directory replacements require manual review in Git.
- Pause automatic delivery and retain the worktree when verification changes the target checkout.
- Validate event history before restoring a board. Preserve the current board and any pending restore if a candidate has unreadable events.
- Keep the plan monitor and saved token totals in sync when a usage write fails.
- Show command output once, preserve output from older logs and keep parallel replies and tools separate across threads and turns.
- Restore the previous launch profiles when Studio cannot save an edit. Report disabled integration tests as skipped.

## 10.9.7

- Preview multiple untracked files in a single Git diff using a disposable index. Preserve the staged selection, ignore rules and review size limits.

## 10.9.6

- Reuse completed workflow stages after the developer changes indexed symbols. Keep checking Git state, project guidance and task inputs.
- Validate coordinator assignments before saving or reusing them. Retry can request a corrected response without starting a new thread.

## 10.9.5

- Detect staged edits during review, show both diffs and protect partially staged files from replacement.
- Recheck delivery settings before committing. Keep finished results in Review when Git is busy or a merge check fails.
- Let a project rename or queue pause leave active delivery unchanged.

## 10.9.4

- Keep timeout details visible on the Git panel and preserve verified results if cleanup times out.
- Check that local delivery failures preserve results while merge failures still require attention.

## 10.9.3

- Accept fenced JSON assignments and reject malformed or duplicate specialist requests.
- Skip unreadable source files during indexing and clear stale scheduler errors after starting an idea.
- Recognize breaking commit prefixes without treating ordinary punctuation as a major change.

## 10.9.2

- Commit long file selections in one Git operation without including unrelated staged changes.
- Report the command and timeout when Git takes too long. Keep user cancellation separate.

## 10.9.1

- Keep completed work available for review when Git cannot inspect or commit local changes.
- Let active deliveries finish while a project queue is paused. Reuse matching workflow stages after plan recovery.
- Count independent review activity, suspend inactivity checks during verification and explain idle stops.

## 10.9.0

- Check each production assembly separately alongside combined line and branch coverage.
- Test overlapping scheduler holds, stale Git reviews, invalid recovery data and incomplete agent responses.
- Exercise Studio draft handoff, source editing, browser evidence and activity navigation.

## 10.8.0

- Finish pending restores before opening workspace files. Wait for in-flight backups and retention work at exit.
- Preserve edits made during Markdown import and use owned file pickers in planning and review.
- Exercise recovery, plan staging, Git review and local preview feedback through desktop tests.

## 10.7.1

- Require confirmation before a restored edit can replace newer task fields. Legacy drafts also get this check.
- Close completed runs even when worker, resource, time or usage limits prevent new work.
- Preserve Unicode characters at title and preview boundaries.

## 10.7.0

- Expand regression checks for local release commands, update handling, workspace persistence and scheduling failures.
- Update YamlDotNet to 18.1.2 and verify workflow import and export.
- Show the singular form when the screenshot comparison finds one changed pixel.

## 10.6.0

- Preserve recent commands across label changes and migrate older labels when you next invoke a command.
- Use typed editor actions in menus and shortcuts. Separate screenshot drawing and editor preferences from window commands.

## 10.5.0

- Centralize plan scope, worker tracking and recovery. Share automatic scheduling rules with the board's waiting explanations.
- Explain manual starts in supervised mode and identify unfinished prerequisites on the board.

## 10.4.2

- Read wheel modifiers once per event. Verify nested scrolling independently with direct and animated input, including horizontal movement and reversal.

## 10.4.1

- Reject obsolete task edits and preserve newer changes or deletions.
- Keep completed plans in history without reporting a pause. Plan Stop counts only workers started by the plan.

## 10.4.0

- See why a queued task is waiting on the card and in its summary.
- Use F8 or Next item to visit outstanding approvals, questions, failures and reviews across projects.
- Read formatted replies, tables and code on the board. Web links show a confirmation before opening.
- Ctrl+K prioritizes recent commands, projects and tasks and accepts abbreviated searches.
- Open Quick task with Ctrl+Alt+N. Expand to the full editor at any time without losing text.

## 10.3.0

- Press Escape to dismiss an open picker in Ideas or Studio while keeping your work open.
- Follow browser checks from the Studio footer. Cancel a check during launch, preview or replay while keeping local services running.
- See selected tasks and full access grants before a plan starts. Unavailable actions are disabled and the monitor explains what prevents a new run.
- Added Windows accessibility names to project setup, Ideas, planning and Studio fields. Repeated plan fields identify their task number.

## 10.2.1

- Keep MCP arguments readable at 960 × 600. Review request bodies before sending, with bearer credentials kept separate.
- Collapse architect settings, compact attachment previews and resize the conversation and prompt with a divider.
- Return to the selected card from other stages. Repeated search results reveal the card and scroll it into view.

## 10.2.0

- Put New idea, Run plan, Board, Run & preview and Git history in the sidebar. Separate Start task from Run app, show launch controls by service state and offer diagnostics after output arrives.
- Support 960 × 600 windows with stage tabs, live counts and a collapsible project list. Preserve the selected task, virtualized lanes and wide layout. Keep task permissions near priority and draft actions in view.
- Open the execution log directly after five quiet minutes. Distinguish questions from approvals and reset idea scheduling to a selected run when returning to the discussion.
- Show the chosen scheduling option in Ideas and keep board colors readable after a theme change.

## 10.1.0

- Show delayed activity indicators for startup, planning, Git, model loading and data operations. Respect Windows motion preferences and distinguish running tasks from approval waits.
- Default idea creation to a selected run. Explain project and global scheduling effects before confirmation and label one-time approvals consistently.
- Name task cards and editor tools for screen readers, focus the title when editing and return focus when closing.

## 10.0.3

- Keep task drafts on close or Escape and ask before discarding. Retain the editor and its attachments if writing fails.
- Label task creation and editing separately and show whether automatic starts are enabled.

## 10.0.2

- Report completion of queued workspace saves as soon as the writer finishes the batch, including during shutdown.
- Keep board cards and scroll position when plan token usage changes. Refresh access labels when project restrictions change.
- Keep the same event visible and selected when the live task log advances, including repeated text and wrapped lines. Clear a selection when its event leaves the page.
- Preserve rapid wheel steps with Windows animations disabled, including reversals, nested panes and horizontal scrolling.

## 10.0.1

- Reject incomplete review notes before a restore can be scheduled. Preserve damaged local settings for recovery.
- Retry unsaved review drafts and show a warning until the latest edit is saved.
- Keep screenshots available to backups and restores after a failed save. Check for other references before removing an image.

## 10.0.0

- Start Studio sessions in a single operation. A busy project, worker limit or active plan can reject a request without leaving a queued task behind.
- Save unsent review text and screenshots per task, flag drafts from earlier attempts and keep the draft after a failed send. Remove obsolete drafts when deleting a task.
- Keep unconfirmed app defaults out of subsequent saves. Show where to find damaged settings and preview task, idea, draft and screenshot counts before scheduling a restore.
- Render only the visible portion of large board lanes and reuse cards when selection changes. Smooth wheel movement, pass scrolling to the surrounding pane at a boundary and retain the reading position in live output.
- Improve light and dark theme contrast for primary actions, priorities, validation messages and source code. Load attachment thumbnails and linked files in the background.
- Include the latest test and delivery evidence from the current attempt in plan reports even when it falls outside the latest log page.
- Keep CPU holds active across changes to scheduling limits. Report service cleanup failures without hiding an earlier acceptance failure or cancellation.
- Check path-based file readers and writers at build time and exercise large lanes, nested scrolling, failed writes and interrupted reviews in desktop tests.

## 9.7.1

- Match confirmation dialogs, warnings and notices to Selkie’s light or dark theme. Long messages scroll while the action buttons stay visible.
- Name the action in task access and deletion prompts. **Cancel** has initial focus, and pressing Esc leaves the task unchanged.
- Match standard tool window title bars to the active palette on Windows 11 while respecting high contrast settings.

## 9.7.0

- Choose Full access for individual tasks or all eligible tasks when approving an idea plan. The architect stays read-only.
- Grant or revoke access from an idle task’s Summary. Revocation keeps the result and transcript and starts a fresh thread on the next turn.
- Show access on board cards and list saved grants across projects in Overview. Explain when project or workflow limits prevent a grant.
- Use a high-contrast S on the Windows taskbar and notification tray. Keep the existing header logo and executable icon.

## 9.6.0

- Add a Windows Release coverage check across all production assemblies with 80% line and 70% branch thresholds.
- Test the workflow canvas, command shortcuts, local shells, service groups, review confirmations and delivery with temporary projects.
- Cover repository scans, changed Git page boundaries, invalid settings, language detection and failed Codex turns.
- Wait for draft saves before reopening or removing a temporary test workspace.

## 9.5.0

- Open, reload and save source files off the UI thread. Move workflow, language profile and SQL file operations off the dispatcher.
- Make native dialogs replaceable per window. Exercise the desktop registrations, Codex process and language server protocols with offline fixtures.

## 9.4.0

- Pause automatic scheduling consistently on dispatch failure, including timer wakeups, bulk queueing and follow-up starts.
- Separate cancellation from plan persistence. Stop remaining plan workers when their budget can no longer be saved.
- Share cleanup between Stop All and application shutdown. Concurrent stops await the same operation and failed cleanup can be retried.

## 9.3.1

- Cancel plan workers before writing the stop request. Preserve a queued card if its automatic start fails.
- Run pending service cleanup on exit and Stop All, even after the launcher exits.
- Check packaged bytes against the reviewed files and include verified merges with cleanup warnings in project reports.

## 9.3.0

- Recover an interrupted restore before loading the board and workspace settings. Keep the safety ZIP after a successful import.
- Check existing task IDs in batches, index per-attempt events and stop searching each task's history at its first match.
- Keep Stop responsive while ordinary log output waits on storage. Drop expired daily totals from memory.
- Check UI dependencies and blocking calls during the build. Keep the read-only Node bridge compatible with schema 7.

[Upgrade and recovery](docs/release.md#before-upgrading)

## 9.2.0

- Write snapshots of workspace settings in the background. Wait for explicit saves and flush pending drafts on exit.
- Separate Studio service management, file browsing and browser checks from window event handlers. Use one injected launch factory.

## 9.1.0

- Give board clients smaller interfaces and separate completion decisions, plan admission and usage reporting from scheduling.

## 9.0.2

- Protect active plan tasks from reordering and replanning. Reject ambiguous service names and run optional stop commands once after launcher exit.
- Match non-ASCII text in log searches without requiring the original capitalization.

## 9.0.1

- Pause scheduling after a failed completion write and surface interrupted work. Resume supervised plans in order and defer automatic service launches during edits.
- Preserve token charges after task deletion and restart. Upgrade existing boards to SQLite schema 7.

## 9.0.0

- Follow project activity from tasks and idea conversations to application launches and Git commits.
- Edit existing checkout files with highlighting, find and line navigation. Saves check for external edits.
- Launch a local prototype from a single command review and replay the last failed browser scenario with fresh evidence.
- Switch Studio to Focus mode, navigate visible tabs by number and use coding chat on smaller screens.
- Review ignored .NET build directories and recycle a selected folder. Identify interrupted tasks in the command palette.
- Cancel superseded file scans, keep a bounded set of completed service logs and preserve scroll position while reading chat.

[Daily development guide](docs/selkie-9.md) · [Upgrade and recovery](docs/release.md)

## 8.0.0

- Create a repository from seven tested starters, reuse personal templates and review a paused queue of dependent tasks. Optionally generate Compose settings for PostgreSQL or SQL Server.
- Prepare local services from language profiles, restore dependencies and diagnose runtime errors. Pick UI elements in Preview and check for clipping and occlusion.
- Work in a coding session beside the source, review a file patch or compare isolated variants. Open PowerShell tabs from Studio.
- Browse SQLite, PostgreSQL and SQL Server development data, review SQL and capture a small table before changing it.
- Revisit recent tasks, search conversations and code, review memory suggestions, inspect checkout sizes and assign shortcuts.
- Preview and clean solution build outputs with [Clean.ps1](build/Clean.ps1).

[Local prototype walkthrough and screenshots](docs/selkie-8.md)

## 7.0.0

- Choose a main project language. Existing projects keep default .NET checks. Java, Node.js, Python, Rust, Go and custom commands share the same planning, verification and Studio workflow.
- Detect manifests and local wrappers, adjust commands, configure dependencies and check affected components. Full release and automatic delivery checks cover every component.
- Inspect source declarations across languages. Request file symbols from an approved local language server or Tree-sitter.
- Exchange versioned JSON profiles and create single-file prototypes from Studio templates.

[Language profiles and upgrade notes](docs/language-profiles.md)

## 6.0.0

- Resume approved plans with their original reported budget and inspect a bounded timeline. Rotate local workspace backups on a daily schedule.
- Start dependent services from saved profiles, inspect logs, check ports and inject a per-checkout credential. Run HTTP, MCP and browser assertions after .NET tests with optional service startup and cleanup.
- Cache C# declaration summaries by content, flag stale memory paths, report browser exceptions and compare screenshot pixels.
- Serialize likely overlapping edits and validate two committed tips in an independent Git integration checkout.
- Resume project chat, attach files, fork excerpts, draft cards and explicitly reuse notes across projects.
- Set global workers, local scheduling hours and a reported token threshold. Inspect daily usage, resource holds and weekly totals.
- Navigate with Home, Plan, Develop, Run and Review. Search code locally, save pane layouts and float task output.

[Local workflow and upgrade notes](docs/selkie-6.md)

## 5.0.0

- Run an approved set of cards in supervised, assisted or autonomous mode. Monitor reported tokens, pause or stop, resume a saved selection and copy a report.
- Test local HTTP and MCP services, inspect OpenAPI operations, store reusable requests and prepare a fix from a response. Compare screenshots and locate exceptions in run output.
- Save optional Git checkpoints before attempts. Compare committed versions and create recovery branches without rewriting the original branch.
- Scan tracked .NET sources, view project and EF Core dependencies, discuss impact and review architecture suggestions before saving them.
- Preview release increments, verify the checkout, prepare a .NET publishing profile, create release branches and optionally push a tag or create a GitHub draft after confirmation.
- Group project settings and add keyboard shortcuts. Load workspace preferences outside the dispatcher and cache ordered tasks for each committed board snapshot.

See the [5.0 walkthrough](docs/selkie-5.md) for operational limits and examples.

## [4.4.0](https://github.com/ntulenev/Selkie/tree/v4.4.0)

- Search all reachable local commits by message, author, hash prefix or UTC commit date. Limit results to the current branch and page back through matches.
- Append graph rows without rebuilding earlier lanes or reloading the selected patch. Read working tree status separately with a 500-entry preview.
- Stream changed paths into 250-file pages, pick a directory, and filter by current or previous name.
- Preview large patches with an explicit truncation banner. The task review and delivery limits remain unchanged.
- Add repeatable WPF checks for 100,000 commits, 1,000 merges, 10,000 changed files, 12,000 long paths and a 3.6 MB text patch.

## [4.3.1](https://github.com/ntulenev/Selkie/tree/v4.3.1)

- Preserve a cleared Full access checkbox in autosaved and kept task edits. Drafts cannot grant access.
- Block saving a recovered draft until missing prerequisite links are explicitly removed. Keep all valid links.
- Rerun workflow stages on retry when a request for changes includes screenshots.
- Check the current workspace and managed screenshots before scheduling a restore. Keep any existing pending restore if validation fails. Startup still creates a fresh safety backup.

## [4.3.0](https://github.com/ntulenev/Selkie/tree/v4.3.0)

- Separate queue selection, attempt execution and Git delivery from board synchronization. Keep exclusive Git access until the terminal state is ready.
- Keep a verified merge accepted if optional worktree cleanup is cancelled. The final event includes the cleanup warning.
- Decode Codex plans and review verdicts behind a typed adapter. Reject malformed or ambiguous suggestions before they reach the editor.
- Separate project editing, task commands and notifications while preserving desktop bindings.
- Use shared attachment rules for drafts, tasks, idea history and imports. Resolve diagnostics, updates, archives and log retention through focused interfaces.

## [4.2.1](https://github.com/ntulenev/Selkie/tree/v4.2.1)

- Preserve the active queue pause when saving project settings. Reject conflicting project edits.
- Publish manual merge acceptance together with dependent launches.
- Check idea records, prerequisite ownership and cycles before restoring a board.
- Require referenced clipboard images to match their approved contents at backup and restore.

## [4.2.0](https://github.com/ntulenev/Selkie/tree/v4.2.0)

- Keep removed clipboard images out of new backups. Preserve images referenced by tasks, follow-ups, saved drafts and idea conversations.
- Validate profiles, scenarios, templates and workspace collections on startup and before scheduling or applying a restore. Older files can omit newer settings.
- Let the board display its last committed state while storage is busy. Draft autosaves now share an ordered background writer that combines pending changes.
- Show task completion and the start of its dependent tasks in the same board update so the queue no longer appears idle between them.
- Separate draft editing, command search and prototype service control from WPF coordination. Cancel local readiness checks when the studio closes.
- Keep task, project and discussion identifiers distinct through scheduling and persistence. SQLite remains at schema 6 and existing GUID strings are unchanged.
- Enforce logger forwarding, configuration boundaries and presentation I/O rules with compiler checks.

## [4.1.0](https://github.com/ntulenev/Selkie/tree/v4.1.0)

- Give maximized windows more breathing room. Keep the original seal artwork in the title bar and the new icon on the Windows executable and tray.
- Separate project actions from the global scheduler. Open ideas and plans from the arrow beside **New task**. Find project options under **•••** and app preferences under **Settings**.
- Press **Ctrl+K** to find commands, projects and task titles. Use **Ctrl+Enter** to include saved tasks and logs across projects.
- Inspect **Summary**, **Changes**, **Conversation** and **Log** in place. Pin the log alongside another tab and keep the split across sessions. Task actions follow the selected stage.

## [4.0.0](https://github.com/ntulenev/Selkie/tree/v4.0.0)

- Connect local launch, browser acceptance, feedback and delivery in the prototype workspace.
- Show a dedicated Selkie icon in the taskbar, notification area, executable and Windows distribution.

## [3.9.0](https://github.com/ntulenev/Selkie/tree/v3.9.0)

- Export a reviewed build folder as a local versioned ZIP with release notes and checksums.

## [3.8.0](https://github.com/ntulenev/Selkie/tree/v3.8.0)

- Run bounded WebView2 acceptance scenarios, capture evidence and prepare an AI review.

## [3.7.0](https://github.com/ntulenev/Selkie/tree/v3.7.0)

- Create single-file prototypes and reusable architecture and stack presets.

## [3.6.0](https://github.com/ntulenev/Selkie/tree/v3.6.0)

- Browse project or worktree files and prepare AI requests from selected code.

## [3.5.0](https://github.com/ntulenev/Selkie/tree/v3.5.0)

- Launch trusted services, preview local pages and annotate screenshots for a task or follow-up.

## [3.4.0](https://github.com/ntulenev/Selkie/tree/v3.4.0)

- Edit shared project architecture, stack, conventions and notes in Project memory (Ctrl+Shift+M).
- Record dated architectural decisions and retire outdated ones without losing their rationale.
- Extract short summaries from accepted task results locally. Edit, exclude or reset summaries and opt into sharing them with future agents.
- Preview a draft against a task or idea before saving it. SQLite schema 6 stores summary overrides separately from the original answers.

## [3.3.0](https://github.com/ntulenev/Selkie/tree/v3.3.0)

- Browse project history across local and remote-tracking branches with a commit graph, tags and merges.
- Search the loaded history, review changed paths and read a file patch against the first parent. Inspect pending files without changing Git state.

## [3.2.0](https://github.com/ntulenev/Selkie/tree/v3.2.0)

- Create a local repository on main, open an existing checkout or start from an unsent idea.
- Reuse technology stacks, coding standards and Codex skills across projects. Set a default workflow for new tasks.

## [3.1.0](https://github.com/ntulenev/Selkie/tree/v3.1.0)

- Discuss ideas with a read-only architect and turn approved plans into linked tasks.
- Save conversations, attachments and editable drafts per project. Reopen an idea to track progress and add more work.
- Review priorities, dependencies, acceptance criteria, workflows and model choices before creating cards. Choose whether to start scheduling.
- Upgrade SQLite to schema 5 with a pre-migration backup and retain bridge support for schema 4.

## [3.0.0](https://github.com/ntulenev/Selkie/tree/v3.0.0)

- Chain specification planning, bounded implementation, verified local delivery and release review. Read the updated walkthrough before enabling automatic merges.

## [2.9.0](https://github.com/ntulenev/Selkie/tree/v2.9.0)

- Bound recovery reads, avoid full queue scans at capacity and keep advisory reviews out of automatic delivery.

## [2.8.0](https://github.com/ntulenev/Selkie/tree/v2.8.0)

- Offer a read-only board CLI, REST and MCP tools, provider tool inventory and local verification presets.

## [2.7.0](https://github.com/ntulenev/Selkie/tree/v2.7.0)

- Compare delivery and token usage by project, task, role and requested model. Add a reported token stop per attempt.

## [2.6.0](https://github.com/ntulenev/Selkie/tree/v2.6.0)

- Open local preview, PowerShell and Markdown task tabs from a keyboard command palette.

## [2.5.0](https://github.com/ntulenev/Selkie/tree/v2.5.0)

- Gate small local fast-forwards on explicit project policy, worktree checks and post-merge verification.

## [2.4.0](https://github.com/ntulenev/Selkie/tree/v2.4.0)

- Preview relevant C# symbols, constructor dependencies, namespace conventions and accepted feedback.

## [2.3.0](https://github.com/ntulenev/Selkie/tree/v2.3.0)

- Delegate bounded read-only tasks to specialists, route models and serialize tasks sharing a planning path.

## [2.2.0](https://github.com/ntulenev/Selkie/tree/v2.2.0)

- Plan up to 50 cards from Markdown and track milestones, dependencies and scheduling priority. Schema 4 adds a roadmap path.

## [2.1.0](https://github.com/ntulenev/Selkie/tree/v2.1.0)

- Recover completed isolated workflow stages, wait for reported quota resets, stop inactive work on a timer and read TRX test outcomes.

## [2.0.0](https://github.com/ntulenev/Selkie/tree/v2.0.0)

- Merge a reviewed isolated branch and mark the task done in one confirmed action. Dependent work can start once the reviewed commit is present on the project branch.
- Follow the [local delivery guide](docs/developer-guide.md#7-use-the-local-delivery-controls-in-20) from environment checks to an annotated tag.
- Desktop clients and custom adapters should account for new project policy, context and release APIs. Back up the workspace before updating. Existing projects keep automatic fixes, file indexing and automatic commits off.
- This milestone focuses on local work. New GitHub and Jira integrations and CI monitoring remain deferred.

## [1.9.0](https://github.com/ntulenev/Selkie/tree/v1.9.0)

- Support local verified commits, merge restrictions and confirmed semantic version tags.

## [1.8.0](https://github.com/ntulenev/Selkie/tree/v1.8.0)

- Preview project memory and rank relevant tracked paths for plans and tasks.

## [1.7.0](https://github.com/ntulenev/Selkie/tree/v1.7.0)

- Limit project permissions and retry failed standard task checks within a fixed budget.

## [1.6.0](https://github.com/ntulenev/Selkie/tree/v1.6.0)

- Check project readiness before dispatch and define local provider contracts.

## [1.5.0](https://github.com/ntulenev/Selkie/tree/v1.5.0)

- Run board initialization, edits, searches and history reads off the WPF dispatcher. Browse log pages and opt into cleanup of verbose events on completed tasks.
- Migrate SQLite with version checks and automatic safety copies. Back up the workspace and stage restores from App settings.
- Record local crash diagnostics and export a report on demand. See the running version under the logo and use consistent desktop controls.
- Show prerequisite choices reliably in the task editor. Prevent reusable MSBuild workers from holding verification output open.
- Follow the [.NET developer guide](docs/developer-guide.md) through four real Codex tasks, from a clean ASP.NET Core solution to a live currency MCP call.

## [1.4.0](https://github.com/ntulenev/Selkie/tree/v1.4.0)

- Design reusable workflows on a zoomable canvas. Drag nodes and wire success and failure routes.
- Run parallel read-only agents, combine their findings at a Join and control corrections with local and global limits.
- Add human decisions, project-authorized .NET checks and read-only release preparation.
- Watch individual nodes run from a task and exchange validated templates as JSON or YAML.

## [1.3.0](https://github.com/ntulenev/Selkie/tree/v1.3.0)

- Configure reusable agents with their own model, reasoning effort, instructions, Codex skills and permissions. Start from six editable profiles and two workflows.
- Choose one agent or a workflow for a task. Drafts, templates and queued tasks retain their selected settings when the library changes.
- Require plan approval, return failed reviews, QA findings and failed project checks to the developer, and approve read-only release preparation. Set per-attempt limits on corrections, turns and elapsed time.
- Follow role changes and verdicts in the transcript. Token totals combine reported usage across role conversations.
- Existing tasks keep standard execution. The SQLite upgrade adds an optional workflow snapshot.

## [1.2.0](https://github.com/ntulenev/Selkie/tree/v1.2.0)

- Compare highlighted code side by side or switch to unified patches. Select individual pending files for a commit and open changed files in Zed, Rider, Visual Studio or VS Code.
- Keep local comments on either side of a diff and turn them into a follow-up draft.
- Configure task branch naming per project. Existing task branches keep their original names.
- Check prerequisite commits before starting dependent tasks or merging them. Preview conflicting paths and draft a resolution request without starting a merge.
- Remove clean merged worktrees on confirmation, retain the branches and reattach them for follow-ups.
- Create draft pull requests and check review status on GitHub.com using the local GitHub CLI.

## [1.1.0](https://github.com/ntulenev/Selkie/tree/v1.1.0)

- Monitor all projects on Overview and answer live questions or make one-time approval decisions inline.
- Follow streaming replies, expand tool output, copy highlighted code and preview local file links.
- Browse each attempt's events, messages and raw log. Inspect task and attempt token counts and the latest reported account limits.
- Paste screenshots into tasks and change requests with local previews and fingerprint checks.
- Resize and restore workspace panes, resume the last view and navigate with keyboard shortcuts.
- Upgrade existing SQLite boards with a backup and retain legacy history. Older attempts may lack usage data.

## [1.0.0](https://github.com/ntulenev/Selkie/tree/v1.0.0)

- First stable Windows x64 release. Build a self-contained installer, portable ZIP, checksums and update feed with the pinned Velopack tool.
- Check for stable updates from the tray, or opt into background downloads for the next launch.
- Validate the packaged composition root with an isolated database. Reject stale target revisions and bound large Git previews.
- Includes the task editor, persistent conversations, project queues, tray alerts, attachments, worktree isolation, dependency planning and optional repository verification.

## [0.9.0](https://github.com/ntulenev/Selkie/tree/v0.9.0)

- Run optional dotnet build, dotnet test and independent read-only Codex reviews before human acceptance.
- Back up SQLite before schema upgrades and retain malformed workspace data for recovery.

## [0.8.0](https://github.com/ntulenev/Selkie/tree/v0.8.0)

- Validate prerequisite graphs before dispatch and enforce them for manual starts.
- Generate editable plans in a read-only Codex session and approve all tasks in one transaction.

## [0.7.0](https://github.com/ntulenev/Selkie/tree/v0.7.0)

- Opt into one worktree per task and run up to eight isolated tasks per project.
- Inspect diffs and confirm commits, local merges or branch pushes in the Changes tab.

## [0.6.0](https://github.com/ntulenev/Selkie/tree/v0.6.0)

- Attach images and UTF-8 files, recover drafts and reuse task templates.
- Reorder TODO cards, search across projects, resize the inspector and archive completed work.
- Persist model defaults for new projects, reader size and desktop notifications.

## [0.5.0](https://github.com/ntulenev/Selkie/tree/v0.5.0)

- Continue an existing Codex thread from Review, reopen accepted work and read previous turns in a Markdown conversation.
- Pause a single project, wait for review before automatic dispatch and see the current activity and elapsed time.
- Receive Windows notifications and project badges. Use the tray menu to hide, restore or exit Selkie.
- Upgrade existing SQLite databases in place. Both new project controls default to off.

## [0.4.1](https://github.com/ntulenev/Selkie/tree/v0.4.1)

- Keep a visible margin below the board when task details are closed. The columns and execution log now share the same bottom spacing at normal, minimum and maximized window sizes.

## [0.4.0](https://github.com/ntulenev/Selkie/tree/v0.4.0)

- Write longer descriptions and instructions in a two-column editor with independently scrolling fields.
- Use the dark title bar to toggle the project sidebar, control the scheduler and create tasks.
- Open task details or the execution log fullscreen, switch tabs and return with Escape. The live log keeps your reading position when you scroll up.
- Refresh the README walkthrough with eight screenshots, including both fullscreen tabs.

## [0.3.0](https://github.com/ntulenev/Selkie/tree/v0.3.0)

- Choose a model and a compatible reasoning effort in project settings and task editors. Refresh choices from the local Codex login.
- Enable Full access on individual tasks. Task cards show the grant, and turning it off starts the next attempt on a fresh thread.
- Upgrade existing databases automatically. Existing tasks keep their configured Codex permissions.
- Refresh the screenshots and verify the WPF selectors, model discovery and per-task policies.

## [0.2.0](https://github.com/ntulenev/Selkie/tree/v0.2.0)

- Split presentation, WPF controls, desktop interactions and startup composition.
- Protect project ownership and task transitions with typed IDs and immutable task snapshots.
- Separate text replies from approvals and reject mismatched Codex sessions.
- Load new transcript entries incrementally and preserve output order around approvals.
- Validate Git checkout metadata and keep the existing SQLite schema.
- Add a repeatable six-image desktop walkthrough and architecture, compatibility and WPF tests.
- Centralize NuGet versions and check source conventions with a portable Roslyn analyzer.

The .NET API changed. Callers now use distinct project and task IDs, domain operations on work items and typed human replies. See [the architecture guide](docs/architecture.md) for details.

## [0.1.0](https://github.com/ntulenev/Selkie/tree/v0.1.0)

First experimental Windows release.

- Manage multiple local repositories and prioritize work on a five-column board.
- Run a sequential queue per project, pause dispatch, interrupt tasks and retry saved sessions.
- Stream local Codex activity, answer questions and review approval requests.
- Store task state and execution history in SQLite and recover interrupted attempts.
- Review successful results and accept completed tasks manually.
