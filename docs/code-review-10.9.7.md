# Selkie 10.9.7 code review and improvement plan

**Resolved in [10.9.8](../CHANGELOG.md#1098).** The findings, line references, reproduction patch and measurements below describe the 10.9.7 baseline. Regression cases now run in the regular suites. Optional toolchain jobs can use [Test-Profiles.ps1](../build/Test-Profiles.ps1) to require an executed test for each selected toolchain.

Reviewed `b126d09` on 26 December 2026 with .NET SDK 10.0.404, Git 2.40.0 for Windows and Node 24.22.1.

**Fix Git selection and automatic delivery first.** A failed selective commit can leave an unchecked file staged. Automatic delivery can also mark a changed target as verified and remove the task worktree. Until these are fixed, use manual review for file-to-directory replacements and for projects whose checks rewrite tracked files.

## Evidence and scope

The standard Release build had zero warnings and errors. The [release coverage script](../build/Test-Coverage.ps1) enabled the browser and session stress checks. The two suites reported 508 passes (315 core and integration, 193 desktop), zero failures and two explicit skips for authenticated Codex checks. All [coverage thresholds](../build/Assert-Coverage.ps1) passed.

Nine **additional** regression cases failed in a separate Release build of the same commit with test changes only. They exercise the seven findings below using disposable repositories, a temporary SQLite database, a test verifier and simulated event sequences. The original source and test suites are unchanged.

## Fixes in recommended order

### 1. High · Keep unchecked files out of the index

[GitWorkspace.cs, lines 178–189 and 336–347](../src/Selkie.Persistence/GitWorkspace.cs#L336) passes the same selection to `git add -A` and `git commit --only`. A literal path can still name a directory.

- **Reproduction** — Replace a tracked `src/demo.cs` file with a directory containing `unchecked.txt`. Select only the deletion of `src/demo.cs`. The commit failed, leaving the deletion **and** the unchecked child staged. No commit was created.
- **Change** — Detect file/directory conflicts before touching the real index. Reject ambiguous selections with an actionable message, or prepare the exact selected entries in a temporary index. Avoid resetting unrelated staged work on failure.
- **Done when** — An unchecked child never enters the index or commit. A rejected operation preserves HEAD, the previous index entries and working files. Cover both directions of the file/directory transition and an unrelated staged file in [WorktreeTests](../tests/Selkie.Tests/WorktreeTests.cs).

### 2. High · Check the target checkout after automatic verification

[AutomaticDelivery.cs, lines 53–68](../src/Selkie.Core/AutomaticDelivery.cs#L53) verifies the target, then compares a new task review with the merged snapshot. [Inspect](../src/Selkie.Persistence/GitWorkspace.cs#L250) reads the target branch and commit, but reads status and patches only from the task checkout. [GitReview.Matches](../src/Selkie.Abstractions/GitReview.cs#L33) cannot detect an uncommitted target edit.

- **Reproduction** — Have a verifier rewrite a tracked target file after the fast-forward and return success. Delivery returned `Accepted = true` and removed the task worktree with cleanup enabled. The edit remained in the target checkout.
- **Change** — Require the expected target branch, commit and a clean target index and working tree after verification. Reuse the interrupted-delivery path on a mismatch. Preserve user edits and the task worktree.
- **Done when** — Staged, unstaged and non-ignored untracked target changes leave the task in Review, pause the project and prevent dependent launches. A clean verification with only ignored build output can still succeed. Keep the existing cleanup-warning behavior.

### 3. High · Detect unreadable history before restoring a board

[DatabaseSnapshot.ReadValidated](../src/Selkie.Persistence/DatabaseSnapshot.cs#L45) checks SQLite integrity, charges, projects, tasks and ideas. Ordinary event payloads are decoded later by [BoardContext](../src/Selkie.Persistence/BoardContext.cs#L59) when [history is read](../src/Selkie.Persistence/SqliteStore.cs#L253).

- **Reproduction** — Save an agent event, then replace only its `Entry.Context` with malformed JSON. Snapshot validation succeeded. Reading the affected page threw a JSON exception. This was reproduced at the database validation boundary used by [archive import](../src/Selkie.App/Hosting/WorkspaceArchive.cs#L239).
- **Change** — Stream non-null event contexts through the production converter before accepting a candidate. Include the failing entry ID in diagnostics. Preserve the ability to make a recovery copy of a damaged database.
- **Done when** — [StorageTests](../tests/Selkie.Tests/StorageTests.cs) reject unreadable candidate history and accept legacy null contexts. [BoardRestoreTests](../tests/Selkie.Desktop.Tests/BoardRestoreTests.cs) verify that a bad ZIP leaves the live board and any earlier pending restore unchanged. Include a large history to check memory use.

### 4. Medium · Commit staged deletions and renames

[CommitPathsAsync](../src/Selkie.Persistence/GitWorkspace.cs#L336) tries to add an already removed path back to the index. Both `git rm` and `git mv` followed by **Commit selected** failed with a pathspec error. A control run of `git commit --only` with the full selection succeeded in both cases.

Use separate lists for paths needing staging and paths included in the commit. Preserve staged deletions in the commit list. Test selected and full commits, renames, mixed changes, large literal selections and unrelated staged content. Implement alongside item 1.

### 5. Medium · Publish plan usage only after SQLite succeeds

[CountPlanUsage](../src/Selkie.Core/Board.Plans.cs#L84) calls [AddUsage](../src/Selkie.Core/PlanExecution.cs#L63) before saving. Extending the [existing failed-write test](../tests/Selkie.Tests/SchedulerTests.cs#L1928) exposed a mismatch. The [monitor](../src/Selkie.App/Views/PlanMonitor.xaml.cs#L75) reads 51 tokens while both the active run and SQLite report 0. Workers did stop as intended.

Compute the prospective value under the board lock and publish it after the transaction succeeds. Keep the failure pause and cancellation. Assert agreement across the monitor, active run, usage ledger and resumed run after a rejected write, including a failure following a successful charge.

### 6. Medium · Show command output exactly once

[Protocol](../src/Selkie.Codex/Protocol.cs#L192) joins a status line and aggregate output. [ConversationMessage](../src/Selkie.Presentation/ViewModels/ConversationMessage.cs#L22) treats a trailing newline as evidence that the aggregate is empty. [Transcript](../src/Selkie.Presentation/ViewModels/Transcript.cs#L52) clears buffered output on every command event.

With a streamed `ok` line and the same newline-terminated aggregate, the conversation showed the line twice. With an empty aggregate, the execution log showed it zero times. Distinguish the status separator from the payload and fall back to the corresponding stream only for an absent or empty payload. Test both views with empty, LF, CRLF and unterminated output, including page changes.

### 7. Medium · Keep parallel conversations separate

[Transcript.UpdateConversation](../src/Selkie.Presentation/ViewModels/Transcript.cs#L81) keys live entries by attempt, item and tool flag. Two simulated threads using item ID `1` in one attempt produced one message, `firstsecond`. This demonstrates a collision when item IDs repeat across turns. Live provider frequency is unknown.

Include thread and turn in message identity and isolate pending buffers per stream. Extend [LogSnapshotTests](../tests/Selkie.Desktop.Tests/LogSnapshotTests.cs) with interleaved commands and replies, reverse completion order, page reload and legacy rows without context. Finishing one stream must leave the other visible.

## Coverage priorities

Rates below use the merged Cobertura counts rounded to two decimals. The release gate uses the underlying counts. The desktop accounts for 998 of 1,352 uncovered lines and 1,142 of 1,879 uncovered branches.

| Assembly | Lines | Branches | Required lines / branches |
| --- | ---: | ---: | ---: |
| Abstractions | 94.12% | 91.18% | 90% / 88% |
| App | 85.09% | 73.01% | 82% / 68% |
| Codex | 96.24% | 87.94% | 90% / 78% |
| Core | 94.96% | 87.94% | 93% / 84% |
| Models | 98.42% | 94.12% | 98% / 92% |
| Persistence | 91.26% | 80.22% | 89% / 75% |
| Presentation | 96.93% | 90.21% | 95% / 88% |
| **Overall** | **90.80%** | **82.36%** | **90% / 82%** |

After fixing the reproduced cases, prioritize these unexecuted paths.

| Area | Evidence from this run | Next tests |
| --- | --- | --- |
| [Git recovery](../src/Selkie.Persistence/GitWorkspace.Checkpoints.cs#L75) | The entire `RevertTask` implementation was missed. | Verify a single-commit revert on a recovery branch, stale or multi-commit rejection and a conflict with recovery guidance. |
| [Model routing](../src/Selkie.Core/AttemptExecution.cs#L92) | The routing body at lines 95–106 was missed. | Inject a fake catalog. Cover simple and complex tasks, missing mini models, effort fallback, empty results and explicit overrides. |
| [Starter verification](../src/Selkie.Persistence/GitWorkspace.Initialize.cs#L34) | 21 of 45 lines missed, including verification failure and cleanup. | Force verifier failure and cancellation before publication. Check that the destination stays absent and existing sibling files survive. |
| [Desktop startup](../src/Selkie.App/App.xaml.cs#L22) | 19 of 75 lines covered. Program and StartupProgress had zero in-process hits. | Exercise delayed startup, recovery notices, early shutdown and disposal in isolated processes. Keep the package smoke check as separate evidence. |
| [Studio](../src/Selkie.App/Views/StudioWindow.Services.cs#L64) | Services missed 32 of 105 lines. [Acceptance](../src/Selkie.App/Views/StudioWindow.Acceptance.cs#L56) missed 26 of 69. | Simulate failed profile saves, restore cancellation, replay failure and window closure. Verify controls recover and services stop. |

## Test reporting and release checks

The [coverage script](../build/Test-Coverage.ps1#L9) disables optional toolchain tests. Five profile cases and one Tree-sitter case [return immediately](../tests/Selkie.Desktop.Tests/LanguageProfileTests.cs#L92) and appear as passes in TRX. Report disabled cases as skipped, following [LiveCodexAttribute](../tests/Selkie.Tests/LiveCodexAttribute.cs). Split optional starter builds from the offline [scaffold test](../tests/Selkie.Tests/ScaffoldTests.cs#L15). Require a nonzero execution count for each enabled toolchain job.

Separate checks passed for all four Node bridge tests, analyzer rules, cleanup fixtures, the Release executable's `--verify-package` check, and real npm and Cargo profiles. The authenticated Codex tests, other real profile builds, Tree-sitter, large history fixtures and installer/update flow were outside this run. Coverage excludes XAML and generated code.

### Replay the nine cases

The separate review artifact `selkie-regression-tests.patch` adds eight cases and extends the existing failed-write test. To reproduce the results, place the patch at the root of a disposable checkout of `b126d09` and run the following in a fresh PowerShell session. Expect six failures in Selkie.Tests and three in Selkie.Desktop.Tests before fixes.

```powershell
git apply --check ./selkie-regression-tests.patch
git apply ./selkie-regression-tests.patch
$env:GIT_CONFIG_GLOBAL = 'NUL'
$env:GIT_CONFIG_NOSYSTEM = '1'
$filter = 'FullyQualifiedName~ReviewProbe|FullyQualifiedName~FailedUsageWritePausesOwnedWorkersAndPreservesLastBudget'
dotnet test Selkie.slnx -c Release -m:2 --filter $filter --logger trx
```

### Verify each change

Land each fix with its regression tests. Run the existing checks on Windows with PowerShell 7, Python and WebView2, keeping authenticated checks opt-in.

```powershell
./build/Test-Coverage.ps1
./build/Verify-Rules.ps1
./build/Test-Clean.ps1
node --test build/bridge/bridge.test.mjs
```
