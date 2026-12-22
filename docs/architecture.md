# How Selkie runs a task

The desktop composes a single board per application instance. All views share the same scheduler, active attempts and project queue. Closing a panel or switching projects leaves running work alone.

## Scoped plans and project operations

A scoped run uses the board's dispatch gate. The approved membership filters candidates before the queue reserves capacity. Dependencies, active workers and review holds still use the full board. Only a scoped worker can contribute to its plan budget or be stopped through the monitor. LastPlan holds membership, mode, start time, the reported token total and a bounded timeline. SQLite commits usage events and the run counter together. Startup leaves dispatch paused. Explicit resume checks the recorded session against the latest snapshot. Worker ownership stays in memory. Reported usage deltas feed daily and seven-day totals. Only capacity applies to both manual starts and dispatch. Time, resource and daily usage holds apply to automatic starts.

Local acceptance checks wrap the .NET verifier in the Windows host. An in-memory snapshot binds the selected service profiles, HTTP/MCP requests and optional WebView2 scenario to a checkout path. A test pass can launch the services in dependency order, log assertion verdicts and stop processes in reverse order. No workspace file can arm commands on load.

BoardSnapshot caches immutable ordered task lists per project until a committed transition replaces the snapshot. Project surveys use tracked paths, syntax analysis and bounded reads. Project operations reserve the same Git slot used by task delivery. Checkpoint refs retain committed objects locally. Release actions compare the reviewed branch and commit, and remote actions also validate the tag object and destination.

## Dependency direction

| Layer | Owns | Allowed project references |
| --- | --- | --- |
| Models | Task transitions, identities, paths and human decisions | None |
| Abstractions | Board, repository, storage and coding agent interfaces | Models |
| Core | Dispatch, checkout isolation and project limits, cancellation and recovery | Abstractions |
| Codex | Process lifetime and JSON-RPC requests, notifications and responses | Abstractions |
| Persistence | Git workspaces, .NET verification and SQLite transactions | Abstractions |
| Presentation | Editor drafts, commands, selection and log display | Abstractions |
| App | WPF views, dialogs, dispatcher, configuration and composition | Presentation, Core, Persistence, Codex |

[ProjectBoundaryTests](../tests/Selkie.Tests/Architecture/ProjectBoundaryTests.cs) check the reference graph and constructor dependencies. [Composition](../src/Selkie.App/Hosting/Composition.cs) selects implementations and validates options on startup. The board and adapters live for the application lifetime. Each database operation creates a short-lived context. Each attempt owns a cancellation source. The adapter opens a fresh Codex process for each turn.

## Validation and state changes

1. [BoardEditor](../src/Selkie.Presentation/ViewModels/BoardEditor.cs) keeps unsaved changes separate from the current task. It parses the numeric concurrency limit and constructs a normalized repository path. The model picker reads the local App Server catalogue and shows effort choices for the effective model. Values saved under an earlier provider remain available even when the catalogue cannot be loaded.
2. [Project](../src/Selkie.Models/Projects/Project.cs) requires a name and limits shared checkouts to one task. Isolated projects can use up to eight slots. The board rejects duplicate paths and prevents moving existing tasks to a different checkout. The repository probe checks for Git metadata when registering the project and again at execution time.
3. [WorkItem](../src/Selkie.Models/Board/WorkItem.cs) returns a new snapshot for each permitted operation. Only TODO and stopped tasks can start. Starting increments the attempt number. Retrying preserves the saved thread unless the operator chooses a new thread.
4. [Board](../src/Selkie.Core/Board.cs) claims a slot per attempt and keeps shared checkouts exclusive. It serializes state changes and saves the task and associated history event before publishing a new snapshot. Agent work runs outside the lock. A late callback must still belong to the active session.
5. Review feedback requires the displayed snapshot and a saved thread. A follow-up opens a new attempt on that thread and persists the message with the transition. A failed retry keeps that goal. Reopening accepted work only returns it to Review. Manual starts bypass queue pauses and review holds but always respect dependencies, project limits and checkout isolation.
6. An outstanding question or approval keeps its project slot. A reply must match the displayed snapshot and request kind. Typing “Approve” in a text box cannot grant access. [ServerRequests](../src/Selkie.Codex/ServerRequests.cs) translates explicit decisions into protocol responses. Unknown requests and secret questions fail closed. An explicit Full access grant requests the Codex danger-full-access sandbox and never approval policy for the selected task. Returning to defaults clears the old thread reference.
7. A successful turn or a reopened task can enter Review, and only a reviewed task can enter Done. A failure, cancellation or interrupted request ends the attempt in Blocked. Restarting the application never treats abandoned work as successful.

## Agent workflows

[Workflow](../src/Selkie.Models/Workflows/Workflow.cs) validates the ordered role assignments, access levels and bounds. The editor keeps references to shared profiles while editing. Saving a task pins an immutable value in the nullable SQLite `WorkItem.Workflow` column. A null value selects standard execution. Editing a workflow on a stopped task clears its previous conversation when the snapshot differs.

[WorkflowRunner](../src/Selkie.Core/WorkflowRunner.cs) holds the same board slot and checkout until the attempt ends. It links a timeout to the session cancellation token. The primary profile can resume its thread. Other stages receive the task and relevant stage output in separate sessions. A failed verdict or failed project command consumes a correction. Provider errors, invalid verdicts and budget exhaustion stop the attempt. The runner reserves enough turns for a full pass before starting or correcting work. An approval uses the board's existing waiting state and exact request identity.

[Protocol](../src/Selkie.Codex/Protocol.cs) resolves skill names for the actual checkout and checks the returned session policy before starting each role. Review and QA turns request structured output. Token counters are cumulative per thread. History keeps the latest counter per thread and subtracts the previous attempt's baseline only for resumed conversations.

## Visual execution

A nullable graph inside the existing workflow snapshot selects the graph interpreter. Legacy workflows retain ordered execution. Validation requires a connected graph with one entry, primary implementation and finish. Only bounded failure routes may introduce cycles. Parallel groups admit read-only single-turn branches sharing one Join. Each branch uses an independent session and the board serializes event writes. Node state transitions live in the event context for replay.

## Coordination in 4.3

The board holds the writer lock for state changes and publishes a single revision after scheduling. Project settings retain the current pause state. Only a queue command, an explicit planning decision or an automatic delivery hold changes that state. Saving a stale settings draft rejects a conflicting project edit.

- `QueuePolicy` checks prerequisites and reserves worker slots and roadmap paths for one batch. Manual starts share the checkout rules.
- `IAttemptExecution` prepares the checkout, selects the model and runs the workflow. The board owns cancellation and pending replies. Each workflow keeps its own recovery queue and checkout fingerprint.
- `IAutomaticDelivery` compares the actual commit to the reviewed diff and rechecks the target. The board keeps its Git reservation until it can publish completion or a pause. Manual merge acceptance and dispatch also share a publication. When optional cleanup stops after successful verification, the task remains accepted and the final event records a cleanup warning.
- `IAgentResponses` decodes plans and verdicts in the Codex adapter. The application resolves local workflows and checks earlier-row prerequisites. The desktop receives typed suggestions through `IBoard.PlanAsync`. No response field grants access.
- `BoardInbox`, `TaskCommands` and `ProjectEditorSession` own alerts, selected-task mutations and project editing. The window still binds to the same board command names.

Dependency checks share an iterative traversal for ordinary edits and imported boards. The archive validates the copied database and workspace, resolves all managed references and checks the actual image bytes. It repeats validation before staging and when applying a pending restore. External attachments stay outside the archive.

## Desktop and storage boundaries in 4.2

The board holds the writer lock through persistence, then publishes immutable project and task collections with a state revision. The dispatcher reads the most recent committed collections. The scheduler publishes completion and the resulting dependent launches together, so observers cannot see a false idle interval. Log-only changes update the refresh counter without copying the entire board. A concurrent reader can see the previous state until the write succeeds.

The editor delegates draft recovery, template application and autosave to `TaskDraftSession`. The desktop captures a serialized snapshot before scheduling a file write. A single worker replaces the workspace file atomically and combines pending snapshots. Explicit saves wait for the ordered writer. `BoardSearch` owns asynchronous search results. The window handles focus, navigation and command selection.

`IAttachmentStore` owns bounded file reads, clipboard writes and digest-checked deletion. Backups enumerate references in the captured database and settings, including idea messages. Unregistered legacy files are left on disk. A restore validates the extracted copy before changing the local workspace. Startup can quarantine invalid local settings separately.

The board screen composes the full `IBoard` interface. Editors and commands take narrower contracts for queries, scheduling, tasks, projects, repository operations, project memory and idea planning. Each contract resolves the same singleton. The board delegates completion decisions, plan admission and recent usage accounting to dedicated core types.

Studio delegates service sequencing, checkout scans and browser replay to separate view models. `ILocalRunFactory` provides monitored processes for service launch, restore and acceptance checks. Workspace writes copy collections on the dispatcher, then serialize and replace the JSON file on one worker. Multiple pending changes share the most recent snapshot. Explicit saves await the write and a window close waits for the current draft.

`IRunSession` owns the lifecycle of the approved processes and loopback readiness probes. Closing the studio cancels polling. Approved services continue until explicitly stopped or the application exits.

The C# model uses `WorkItemId` for dependencies and review notes, `ProjectId` for checkout preferences and `IdeaId` for discussions. EF conversions and JSON key converters preserve existing stored values. Code building against the source should pass the typed identifiers directly.

Run `build/Verify-Rules.ps1` after changing the analyzers. The control builds include valid and invalid constructor delegation, a misleading configuration helper name and direct file access through an alias. SEL007 keeps file, process and network operations out of the presentation assembly. SEL008 detects blocking task waits and direct construction of launch, credential, SQLite and Git adapters in views and presentation code.

## Storage and upgrade

The public C# contracts changed in 0.2.0. Project and task keys now use separate value types, task state changes go through domain methods, and the screen consumes the board interface. EF converters keep the 0.1.0 GUID and path representation. Version 0.3.0 adds one SQLite column for task-level Full access. The startup upgrade checks the existing columns in a transaction and initializes every old task with the override disabled. [LegacyDatabaseTests](../tests/Selkie.Tests/LegacyDatabaseTests.cs) exercise a pre-existing SQLite fixture and update its history.

Version 0.5 adds the nullable FollowUp field and the QueuePaused and WaitForReview project flags. The default for both flags is false.

Later schema upgrades add file references, prerequisite IDs, isolation and base revision metadata, plus verification settings. The startup path creates a SQLite backup before applying missing columns in one transaction. Task editor drafts, templates, archives and desktop preferences use a separate local JSON file.

Plans run in a separate read-only thread. Accepting a proposal validates the entire graph and inserts the tasks together. Both manual and automatic starts require accepted prerequisites. The original workspace decision survives retries. Isolated work uses a linked checkout whose top level, branch and common Git directory must match. Review writes recheck the selected snapshot, source commit, destination revision and displayed diff.

Verification runs inside the active slot. Fixed .NET commands run under the host account with a timeout. Optional reviewer turns request read-only access and do not inherit task-level Full access. Reviewer findings go into the transcript. Only a human accepts a task.

## Storage, recovery and diagnostics

The host resolves the SQLite-backed board off the dispatcher. The presentation layer awaits an `IBoardWorker` for saves, searches and page reads. The WPF implementation runs synchronous SQLite operations on worker threads. The board serializes state transitions and budget updates. Each execution worker writes ordinary output outside the board lock. A generation check discards stale pages after selection changes.

History uses exclusive entry ID cursors and at most 256 events per page. Latest follows new output, while older pages stay fixed. Workflow node state for the latest attempt is retrieved separately. Optional pruning targets verbose rows for Done tasks only.

SQLite `user_version` marks the legacy baseline (1), log indexes (2), project execution policy (3), roadmap paths (4), project ideas (5), task memory overrides (6) and token charges independent of task history (7). The store backs up existing data before migration and refuses newer schemas. A staged restore is checked again on startup before board creation. The desktop keeps a safety ZIP and reports local failures. [Recovery instructions](release.md#restore-a-workspace-zip) list the files outside the archive.

## Project memory

Project policy stores architecture, dated decisions and summary sharing alongside the existing stack, conventions and notes. The editor works on a draft. The board rejects changed policy or task snapshots, preserves the current queue state and saves the policy and edited task overrides in a single transaction.

A null override derives a local summary from the accepted result. Empty text excludes the task. Reopening removes the task from eligible context. A new attempt clears a custom summary while preserving a deliberate exclusion. Deleting a task deletes its override. These summaries are independent of log retention and the separate follow-up feedback option.

The context builder ranks active decisions by title and reason, and accepted tasks by title, roadmap and summary. It treats previous answers as untrusted reference data. Preview runs the same selection against draft values without an agent call. Future tasks and planning turns use saved values.

## Project ideas

Each project owns its own discussions. SQLite stores the title, architect profile, local transcript, thread identifier, draft input, file references, editable proposal and linked task IDs. A revision check rejects stale writes. The Codex thread itself stays with Codex.

The board sends discussion and planning turns through a read-only analysis session. It supplies project instructions, context, the current proposal and linked task state. Workflow names resolve against local choices. Approval validates prerequisites and commits the new cards, any project pause change and the consumed proposal together. Only after that commit can the scheduler dispatch work.

The diagnostic journal records startup, shutdown, warnings and exception metadata. Application-domain, dispatcher and unobserved task events share the local journal. No crash upload service is configured.

## Local execution and delivery in 2.0

- Desktop composition injects `IEnvironmentProbe` into the scheduler. Missing required tools block the attempt before a Codex turn. The probe runs a fixed sandbox command and discards raw command output. Custom board hosts can supply their own probe.
- `ExecutionPolicy` is an immutable JSON value on each project. Project and role restrictions limit access independently of the task grant. New options use conservative defaults when absent. Existing templates retain their own correction budgets.
- `ProjectContext` ranks tracked file names against the task or plan. The preview uses the base checkout and execution uses the linked checkout when applicable. File content and secrets are outside the index.
- `IBoard` and `IGitWorkspace` now include local release operations. Release previews are compared against a fresh snapshot at confirmation. Project Git operations exclude concurrent scheduler dispatch for that project. A merge and a SQLite acceptance are separate writes. If acceptance fails after merging, inspect Git before retrying.
- The Windows credential adapter uses a separate per-connection key. Tokens are outside the SQLite store, workspace file and backups. No issue tracker is registered. Existing remote operations remain explicit.

## Desktop verification

[DesktopTests](../tests/Selkie.Desktop.Tests/DesktopTests.cs) loads the actual WPF resources on an STA thread. It drives Save, Approve and Mark done through the bound controls. The test uses an isolated SQLite database and a scripted repository and agent. The README documents the optional screenshot output directory.

## Execution boundaries in 3.0

The scheduler serializes updates under the board lock. It skips busy roadmap paths, holds automatic starts during a reported quota window and stops collecting work once all workers are occupied. An open question pauses the inactivity timer. Reported token limits are best effort.

Checkpoint records share the task history transaction model. Only matching isolated workflows reuse prior sequential stage outputs. The Git adapter fingerprints visible checkout state while the core hashes the effective stage settings and prompt. No authorization decision is restored from a checkpoint.

## Project creation and Git history

Creating a project initializes a fresh sibling directory, records one empty commit and moves the completed repository into its requested destination. A single SQLite transaction registers the project and any first idea. If registration fails after the move, the checkout stays available to open through the existing repository option. Development standards live in the project policy and reusable presets stay in the local workspace.

The history reader asks Git for topologically ordered, NUL-delimited metadata. It checks the overlapping commit when requesting another page. The presentation layer assigns lanes to pending parent IDs and keeps the graph intact during search. File lists and literal-path patches are loaded separately with cancellation on selection changes. The WPF graph only draws visible rows.

Automatic delivery excludes Full access and advisory review. The board keeps its project slot while comparing committed patches, merging a fast-forward and rerunning the verifier in the target checkout. Failure after merge pauses the project for inspection. Host verification and the terminal run on the Windows account. Workflow templates cannot specify plugin executable paths.

The optional Node bridge reads schemas 4, 5, 6 and 7 with a read-only SQLite connection. It exposes paginated project names and card metadata for opted-in projects. It cannot change the queue, execute commands or grant access.

## Prototype workspace

The desktop host owns one run session per board window. A service is identified by the checkout path and profile name. The editor uses GitWorkspace.Location for an isolated task. Profiles, starter templates and scenario text use the workspace library. Process handles and automatic launch approvals stay in memory. State changes carry the project and task snapshots already produced by the board. Session observation never changes scheduler state.

WebView2 allows local top-level navigation and blocks new windows, downloads, permissions and host objects. Local sites may still request external resources. Scenarios use fixed operations with JSON-quoted operands and bounded waits. Browser results and annotated PNGs enter the existing draft and attachment path. Launch commands run outside the Codex sandbox.

Delivery reads a reviewed subfolder and rechecks its file list before staging an archive, README and SHA-256 manifest. Moving that staging folder into a fresh version directory publishes the release locally. The review records a SHA-256 digest for each file. Packaging checks the bytes written against those digests. A changed build output requires a new scan. The filter cannot identify secrets inside files.

## Scheduling and service shutdown

The board separates a committed edit from attempts to start eligible workers. Single edits, batch changes, timer wakeups and worker completion share automatic dispatch. A launch failure pauses the scheduler and publishes a new revision with an error. Cancelling an active plan signals workers before recording the stop event. A usage write failure also stops the affected plan workers.

The desktop session disarms automatic launches and waits for pending operations before stopping services. Stop All and application shutdown share the pending operation. An exited launcher with an outstanding stop command remains eligible for cleanup. A failed command can be retried.

## Desktop tests and coverage

Native confirmations and pickers belong to individual windows. Tests can answer them for a disposable board without replacing global UI state. The desktop test executable also acts as a local stdio peer for isolated Codex and language server processes. The production composition root supplies the same Codex adapter for discovery and execution. Each request still owns its process.

[The coverage check](../build/Test-Coverage.ps1) builds once and collects Cobertura data from both test projects. ReportGenerator merges overlapping hits before evaluating line and branch counts. The check compares unrounded counts, rejects missing production assemblies and writes each run to a fresh directory. [Coverage thresholds](../build/Assert-Coverage.ps1) apply separately to each assembly and require 90% line coverage and 82% branch coverage overall. To review an existing report, pass its `Summary.json` path to the script using `-ReportPath`. Source exclusions cover build intermediates, generated code, XAML and tests.
