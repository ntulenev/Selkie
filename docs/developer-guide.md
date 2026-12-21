# Build an ASP.NET Core currency tool with Selkie

**Using Selkie 5.0** · [Run just these cards, inspect the MCP endpoint and prepare a release](selkie-5.md) · The currency screenshots show the original run. On the [current board](../README.md#find-your-way-around-the-board), use **•••** beside the project name for project settings, tools and pause. Use **Settings** in the sidebar for app preferences and workflows. The arrow beside **New task** opens **New idea** and **Plan with Codex**. Use **Ctrl+K** to find a command by name.

In 3.2 you can also [start a project from an idea](../README.md#start-a-project). For the currency example, use **Ctrl+Shift+N → From idea**, select a parent folder and enter `CurrencyRatesMcp` as the project name. Use `.NET 10, ASP.NET Core, xUnit` for the stack. Ask for a solution with a web host and a test project followed by the four features below. Choose **Create and discuss** to review your draft. This is an alternative exercise. The recorded walkthrough below uses a script that includes scaffolding and build analyzers. Follow it in a separate, fresh folder to reproduce the original run.

Try [New idea in 3.1](#9-plan-a-prototype-with-new-idea-in-31) to turn a conversation into the next batch of tasks.

The original four-card run and its screenshots use Selkie 1.5.0. The [3.0 automation exercise](#8-run-a-supervised-release-in-30) extends the example. The [2.0 follow-up](#7-use-the-local-delivery-controls-in-20) covers project tools and local delivery. The tutorial does not require an external issue tracker or CI service.

Start with an empty Git repository and finish with a working MCP tool. You will run four dependent tasks, review each change and check the result against the [European Central Bank reference rates](https://www.ecb.europa.eu/stats/policy_and_exchange_rates/euro_reference_exchange_rates/html/index.en.html). The tool answers “How many GBP is one USD worth?” from the last successful refresh. Reference rates are for information. The publication date can precede today's date, especially at weekends.

[Setup](#1-create-the-project) · [Queue](#3-build-the-queue) · [Review](#4-run-and-review) · [Live check](#5-call-the-tool) · [Automation](#6-automate-the-repeatable-work)

**How this was recorded.** We ran the four cards using Selkie's scheduler, Codex App Server, a local Git checkout and .NET verification. A test harness drove an isolated SQLite board and saved checkpoints. The screenshots are WPF views of those checkpoints, reopened with the scheduler paused. The project path and model catalogue in the editor are illustrative. No live conversation IDs or personal directories are shown. Each review, Git merge and acceptance was a separate decision. Your code, timings and test counts can vary.

## 1. Create the project

Use Windows x64, Git with a configured author, PowerShell 7.3+, the .NET 10 SDK and the native Codex CLI. Sign in with `codex login` if needed. Follow [Install and update](../README.md#install-and-update) for Selkie. Real turns consume your Codex allowance.

If you installed Selkie from a package, get the matching scripts and build rules in PowerShell first. Run these commands in a directory where you keep projects. Skip this step if you already have the release checkout.

```powershell
git clone --branch v4.4.0 --depth 1 https://github.com/ntulenev/Selkie.git Selkie-lab
Set-Location Selkie-lab
```

From the Selkie checkout, choose a **new** sibling folder. To use the commands below unchanged, keep this shell open throughout the lab.

```powershell
git --version
dotnet --list-sdks
codex --version
codex login status
$selkie = (Get-Location).Path
$repo = Join-Path (Split-Path $selkie) CurrencyRatesMcp
pwsh -NoProfile -File ./docs/examples/New-RatesLab.ps1 -Destination $repo
if ($LASTEXITCODE) { throw 'Fix the setup error before continuing.' }
Set-Location $repo
git status -sb
```

[New-RatesLab.ps1](examples/New-RatesLab.ps1) creates a solution with a minimal web host, a placeholder xUnit test and Selkie's build analyzers. It restores the [ASP.NET Core MCP SDK](https://www.nuget.org/packages/ModelContextProtocol.AspNetCore/2.5.0), checks the build rules, commits the baseline on `main` and switches to `feature/rate-domain`. Expect one passing test and a clean branch. No remote or API key is required. NuGet access is needed for restore. The script refuses an existing directory.

## 2. Configure Selkie

1. Confirm the version under the Selkie logo. Leave the scheduler paused. Choose **New project → Open existing** or **+** beside Projects. Browse to the folder containing `CurrencyRatesMcp.slnx`.
2. Name it **CurrencyRatesMcp**. Choose one concurrent task, leave worktrees off and use **Codex default** for model and effort. The lab uses one shared checkout, so you control the active branch.
3. Enable **Wait for review before the next task**, **Build** and **Test** with **Main language** set to **.NET**. Leave independent review off for this run. These checks execute repository code under your Windows account outside the Codex sandbox. Enable them only in a checkout you trust.
4. Paste the following into **Project instructions** and save. These rules apply to all four cards.

```text
Work only in this checkout, on the current branch. No Git writes or external services.
Implement only this task. .NET 10 Minimal API. Use typed interfaces and constructor DI,
separate domain, application, hosting and adapters by folder. Follow the existing analyzer rules.
One type per file, methods before fields. For every production type and public method include
English XML summaries and param tags for each parameter. Put XML opening and closing tags
on separate lines. Inherit interface docs where suitable. Guard required ILogger parameters
with ArgumentNullException.ThrowIfNull before use. Inject typed options with ValidateOnStart.
Do not modify analyzers, shared build rules or disable warnings. Run dotnet test --no-restore.
Use the preinstalled dependencies. Selkie also runs build and test outside this turn.
Keep final answer short with test results, no local paths or personal data.
```

![Project settings with one worker, review gate, build and test enabled](images/rates-project.png)

## 3. Build the queue

Open **Settings → Workflow designer → Import** and select [rates-workflow.json](examples/rates-workflow.json) from this checkout. Inspect the Developer profile and choose **Save**. This is the recorded graph, renamed **Rates lab** to keep your built-in template intact. To build it yourself, copy **Simple implementation** and set one turn, zero retries and 20 minutes. The graph takes task input, runs a developer and returns the result for human review. The project settings run build and test before the card reaches Review.

Create four **New task** cards in the order below. Use each heading as the title and copy its text block into **Description**. Select your graph under **Workflow or agent**, keep **Normal** priority and leave **Full access for this task** off. Use the right-hand scrollbar to expand **Prerequisite tasks**, tick the previous card and choose **Save**. Leave card 1 without dependencies.

![Second task with its ECB reader prompt and saved workflow](images/rates-task.png)

![Selecting the first task as a prerequisite of the second](images/rates-dependency.png)

### 1. Model the exchange rate snapshot

```text
Replace the placeholder test. Implement immutable dated EUR-based reference rates and cross-rate lookup using decimal arithmetic. Normalize three-letter codes, reject missing, duplicate or nonpositive quotes and unknown codes. Cover EUR, USD to GBP, invalid input and snapshot isolation with deterministic xUnit tests. Keep HTTP, hosting and MCP for later tasks.
```

Check the direction of the division. For 1.25 USD and 0.85 GBP per EUR, one USD buys 0.68 GBP. Mutating the input dictionary must leave existing snapshots unchanged.

### 2. Read the ECB daily reference feed

```text
Implement an HTTP adapter and separate XML reader behind typed interfaces for the official ECB eurofxref-daily.xml feed at https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml. Use bounded, cancellable HTTP and safe XML parsing. Return the snapshot from task 1. Test representative XML and malformed responses offline. Do not start a hosted service yet.
```

Use the [daily XML feed](https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml). Inspect fixtures for the real namespaces and verify that bad XML, duplicate quotes and network failures cannot become valid snapshots.

### 3. Refresh rates in a background service

```text
Publish immutable snapshots atomically in memory. Add a BackgroundService with immediate refresh and configurable interval, cancellation, timeout, logging and last-good retention after failures. Wire DI and validated options in Hosting/Composition.cs or ServiceCollectionExtensions. Replace the placeholder endpoint with /health/ready returning 503 before data and 200 with the rate date afterwards. Add deterministic tests for success, failure and cancellation.
```

The first good response changes readiness from 503 to 200. A failed refresh must keep the previous rate and its original date. Cancelling the host must stop the worker promptly.

### 4. Expose cached rates through HTTP MCP

```text
Map the installed official MCP SDK streamable HTTP endpoint at /mcp. Expose a read-only get_rate tool with string parameters from and to. Include the decimal quote, pair, ECB source and publication date. Return useful tool errors for invalid codes and empty cache. Tool calls must use only the cache. Add tests, including a real HTTP MCP handshake and tool call against a deterministic local fixture, and a concise README with localhost run instructions.
```

Use a deterministic feed for the integration test. Confirm that two tool calls can read the same snapshot without starting two HTTP requests to the ECB.

![Four tasks queued before the first start](images/rates-queued.png)

## 4. Run and review

Choose **Start scheduler**. This affects all eligible projects, so pause unrelated projects first. Only the first card is eligible here. Select it to see activity. Choose **Log** to follow commands or **Pin log** to keep them beside the task. Use the diagonal arrow to expand the log. **Older** pauses following on long runs. **Latest** returns to the live page.

If a card enters **Blocked**, read the reason before acting. In this run the nested CLI could not start its command sandbox and asked for several individual approvals. Inspect the command, working directory and files before approving. Decline anything unexpected. A failed build also blocks the queue. Read the first error, correct it and choose **Retry**. A retry can reuse the conversation and keeps existing file edits.

When the card reaches **Review**, pause the scheduler. Read the **Summary**, open **Changes → Review diff** and verify that the expected tests ran. Use **Request changes** for a correction. For example, ask for a failing test that proves the last good date survives a timeout. Wait for checks to pass again.

### Accept one change at a time

Keep the scheduler paused until the correct branch is ready. From the lab checkout, inspect the files and run the checks. On card 4, [run the live check](#5-call-the-tool) before the merge. The final card may add a README. Stage only the intended changes.

```powershell
git status --short
git diff
dotnet test --no-restore
if ($LASTEXITCODE) { throw 'Fix failing tests before merging.' }
git add -- src tests
if (Test-Path README.md) { git add -- README.md }
git diff --cached --check
git diff --cached
```

Check new files in the staged diff. Once satisfied, use the row for the current card. Keep these arrays in the same PowerShell session.

```powershell
$branches = 'feature/rate-domain','feature/ecb-feed','feature/background-refresh','feature/mcp-endpoint'
$subjects = 'Model exchange rates','Parse the ECB daily feed','Refresh the cache','Expose get_rate over MCP'
$card = 1  # change to 2, 3 and 4 on subsequent reviews
$branch = $branches[$card - 1]
if ((git branch --show-current) -ne $branch) { throw 'Check the active branch.' }
git commit -m ($subjects[$card - 1]) && git switch main && git merge --no-ff $branch -m "Merge $branch"
if ($LASTEXITCODE) { throw 'Resolve the Git error before accepting.' }
if ($card -lt 4) { git switch -c ($branches[$card]) }
git status -sb
```

Confirm a clean checkout on the next branch, or on `main` after card 4. In Selkie choose **Mark done**. Choose **Start scheduler** again for the next eligible card. After card 3 you can check readiness before moving on.

| Review checkpoint | What to look for |
| --- | --- |
| [![First review](images/rates-review1.png)](images/rates-review1.png) | **1 · Domain.** Three cards wait. The first run replaced the placeholder with 19 tests. Check invalid codes, precision and snapshot isolation. |
| [![Second review](images/rates-review2.png)](images/rates-review2.png) | **2 · Feed.** One card is Done. A valid indented XML fixture initially failed because whitespace was treated as a quote. The parser was corrected and all 52 tests passed. |
| [![Third review](images/rates-review3.png)](images/rates-review3.png) | **3 · Cache.** Two cards are Done and 60 tests passed. Check that the clock and feed can be controlled in tests and that cancellation ends the loop. |
| [![Fourth review](images/rates-review4.png)](images/rates-review4.png) | **4 · MCP.** Three cards are Done and 64 tests passed, including a real HTTP handshake with a local fixture. Confirm that the tool reads the cache, reports the publication date and handles unknown currencies. |

Click a checkpoint to inspect the full board.

## 5. Call the tool

For the last review, run the web project from the lab root in a second PowerShell window. Keep the listener on loopback. The sample has no user authentication.

```powershell
dotnet run --project src/CurrencyRatesMcp --no-launch-profile -- --urls http://127.0.0.1:5077
```

Return to your original shell. The service requests fresh XML on startup. A 503 is expected while the cache is empty. Wait for the worker to log a successful refresh, then run these commands.

```powershell
Invoke-RestMethod http://127.0.0.1:5077/health/ready
$client = Join-Path $selkie docs/examples/Get-LabRate.ps1
& $client -From USD -To GBP
& $client -From GBP -To USD
```

[Get-LabRate.ps1](examples/Get-LabRate.ps1) initializes an MCP session, sends the initialized notification, checks `tools/list` and sends `tools/call` for `get_rate`. It accepts JSON or an event stream from the local .NET SDK. You can also connect an MCP client using Streamable HTTP at `http://127.0.0.1:5077/mcp`.

**Check the result.** On the recorded run, readiness returned `{"rateDate":"2026-12-18"}`. The [ECB feed](https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml) listed 1.0704 USD and 0.83648 GBP per EUR. Dividing 0.83648 by 1.0704 gives approximately **0.781465 GBP per USD**. Use quotes from the same publication date when repeating the check. Here is the actual reply from the local service.

```json
{
  "from": "USD",
  "to": "GBP",
  "rate": 0.7814648729446935724962630792,
  "source": "ECB",
  "publicationDate": "2026-12-18"
}
```

The inverse call should return the reciprocal. Multiply the two rates and check for a result close to one. The service log should show the initial ECB download and no additional download for either tool call. Finally, exercise the error path.

```powershell
& $client -From USD -To ZZZ
```

Expect a tool error. A made-up currency must never return a zero price. If the date is old, check the service log. The worker keeps the last successful snapshot on refresh failure. The default interval is one hour. For local troubleshooting you can restart the demo service after fixing connectivity. Stopping the process clears its in-memory cache.

Stop the service with **Ctrl+C**. Finish the Git and **Mark done** steps for the last card. Run `git log --first-parent --oneline` on main to verify the four merges. The queue should be empty. In Selkie, press **Ctrl+Shift+G** to [inspect the Git graph](../README.md#browse-git-history). Select each merge and check the changed paths against its first parent.

![All four real currency tasks in Done](images/rates-done4.png)

## 6. Automate the repeatable work

For the next feature, try adding a second tool that lists available codes. Use **Plan with Codex** and paste this goal.

```text
Add list_currencies to the existing MCP server. Return the snapshot date and sorted codes,
including EUR. Split the work into a domain change, a cache-only MCP tool and an HTTP test.
Make each task depend on the previous one. Preserve get_rate and do not call the ECB from tests.
```

1. **Generate tasks** uses an additional read-only turn. Review the rows and set prerequisite numbers to blank, 1 and 2. Choose **Add to queue** only after checking the project and branches.
2. To let Selkie handle branches for future cards, enable **Isolate new tasks in Git worktrees** before starting them. Keep one slot for dependent work. Commit and merge each prerequisite into the base branch before marking it done. Use [the worktree procedure](../README.md#isolated-branches-and-merging) instead of the shared-checkout commands above.
3. For automatic review, copy **Parallel review** in the designer. Inspect the read-only reviewer, QA and architecture profiles. Set enough turns for all branches, keep retries bounded and check the approval step. Save the graph, then choose it in the task editor while the task is still in TODO. Saved tasks retain a snapshot of their workflow.
4. Start the scheduler. Selkie dispatches eligible work, runs configured checks, records results and pauses for requested decisions. Enable notifications in **App settings** and monitor **Overview → Needs attention**. You still approve sensitive operations, review diffs, merge and choose **Mark done**. A dependency becomes eligible only after acceptance. Fully unattended acceptance and deployment are outside this workflow.

[![Workflow designer showing a parallel review example](../assets/designer.png)](../assets/designer.png)

Before a larger run, create a private ZIP under **App settings → Data & diagnostics**. Keep the Git repository separately. See [backup and recovery](release.md#restore-a-workspace-zip) for the restore procedure.

## 7. Use the local delivery controls in 2.0

Try this on a clean branch after completing the original four cards. Start with **Project tools → Run checks**. A failed sandbox check indicates the local CLI could not run the test command. Test the displayed command from a terminal and check the installation before running longer tasks. If sandbox operation is required, enable **Require a working sandbox**. Diagnostics never grant extra permissions.

![Example environment report in the 2.0 desktop](../assets/tools.png)

1. Under **Project settings**, enable isolated worktrees, one worker, both .NET checks and **Wait for review before the next task**. Set the required merge branch to `main`. Keep **Workspace with approvals** as the maximum access for this exercise.
2. Save the project memory below. Enable relevant tracked paths and check **Project tools → Project context preview** with a card selected.

   > Rates are units per EUR. Preserve decimal precision, keep the last good date and quote together, use deterministic fixtures, and keep the MCP tool cache-only.

3. For a standard task, allow one automatic fix. If a local check fails, the same thread can receive a bounded excerpt from the failed command and make one correction. This consumes another turn and shares the excerpt with Codex. Leave it off if build logs contain sensitive information. Graph-based tasks use their workflow budgets.
4. Choose **Auto-commit tracked source edits** only when you trust the checkout and its Git hooks. Ask for a small change to an existing test, such as a case for two equal currency codes. Add a second dependent card to review the result. Start scheduling.
5. On the first review, inspect the diff. If Selkie skipped auto-commit, review and commit the pending files manually. Choose **Check merge**, then **Merge & mark done**. Confirm the branch and commit. The dependent card can now start against the merged source. Resolve conflicts and repeat review if merging stops. A review-only card that produces no change can be marked done directly.
6. Finish reviews and pause the project. Open **Project tools → Local release**, choose **Minor** and **Preview**. With no existing stable tags, the proposed version is `v0.1.0`. Verify the branch, revision and first-parent commit summaries. Confirm **Create local tag** only if you intend to tag the checkout. Run `git show --no-patch v0.1.0` to inspect it. Pushes, package publication and editing version files remain separate decisions.

## 8. Run a supervised release in 3.0

This exercise builds on the currency server above. The screenshots in this section use the scripted Northwind desktop fixture. The original four-card run remains the record of the live Codex session.

1. Make a backup, commit the working server and create a local branch called `lab/rates`. Verify that `dotnet build` and `dotnet test` both work at the repository root. Start with **Pause scheduler** and **Project tools → Run checks**. Resolve sandbox warnings before attempting unattended work.
2. In **Project settings**, use one isolated worker. Set maximum access to **Workspace with approvals**. Enable both .NET checks and **Block verification when no executed tests are reported**. Keep Full access off. Set a token limit appropriate to your account. Slow or missing provider updates can let the attempt exceed it.
3. Save a short project decision in **Memory**, such as “Keep the last known good rates after a feed timeout.” Enable symbol context if you are comfortable sharing names. Check **Project context preview** against a selected card before dispatch.
4. Save the following text as `rates-next.md` outside the repository. Open **Plan with Codex → Import Markdown**. Review the text and generate a proposal.

```markdown
# Rates freshness
Milestone 1.1 / Currency service / Freshness
1. Add a UTC last-success property to the cached snapshot under src/.
   A failed feed update must preserve the previous timestamp. Add regression tests.
2. Only after the first change, include this timestamp in the existing MCP response.
   Confirm that GBP per USD is unchanged and that an unknown currency still fails.
Keep changes local. Do not commit, tag, push or edit credentials.
```

5. Review the proposed work, titles and test criteria. Set the second card's prerequisite to the first. **Refine proposal** prepares a new prompt from the current proposal. Preserve the original specification if you want to include it again. Choose **Add to queue**. Under **Project tools → Roadmap and dependencies**, follow the first card's **Unlocks** link to check the order.
6. For the first run, leave automatic merge off and use **Merge & mark done** as in section 7. Review failed tests in the execution log. If an attempt is interrupted, **Retry** can reuse sequential workflow results in a matching worktree. Checks and approvals still run. Use **New thread** when the working environment has changed.

![Task snapshot in the developer workspace](../assets/workspace.png)

7. Press **Ctrl+Shift+P** with a project open. Use the command list to compare task results in tabs. The PowerShell tab runs commands at the project root on your Windows account. The preview tab targets a running loopback web page. Use the MCP client from section 5 for protocol tests.
8. To rehearse automatic delivery, stay on the disposable `lab/rates` branch. Set that exact target, require fast-forward, enable automatic commits and automatic merge, and turn off the review hold and independent advisory review. Use these settings only when you trust the repository and accept automatic changes. Optional new-file handling is separate. Start the scheduler. Human questions, failed checks and policy exceptions still need attention.
9. An eligible change must fit the [local delivery rules](../README.md#local-delivery). A change in a separate `tests/` folder should stop in Review. Examine the patch and merge manually. Do not move tests to bypass review. When a project check fails after merging, the project pauses. Inspect the logged revision, restore or revert as appropriate, and verify again before accepting or restarting the queue.
10. After both cards reach Done, repeat the live MCP query. Open **Project tools → Usage and delivery trends**. Pause scheduling, inspect the release notes and confirm a local minor tag only when ready. The [project exporter](../build/Export-Project.ps1) can package an individual trusted .NET project from that tag. Publishing remains a separate decision.

## 9. Plan a prototype with New idea in 3.1

Open the currency server project from section 5. Press **Ctrl+I** and give the idea a short title such as **Explain a stale rate**. Send this message.

> A client calling our MCP tool needs to know when cached rates are stale. I want a small change that keeps existing clients working. Inspect our current response and ask me about the failure cases before proposing work.

The architect runs read-only. Decide whether to use the date of the ECB quote or the last successful refresh. They can differ over a weekend. An example follow-up is below.

> Use the time of the last successful refresh. After 36 hours, keep returning the last good rate and report that it is stale. Use TimeProvider so we can test the boundary without waiting. Keep the existing fields and avoid new infrastructure.

Select **Generate implementation plan**. Look for a testable cache change followed by the MCP response change. Ask for revisions with **Continue discussion** or edit the rows directly. Set the second row's prerequisite to `1`. Include checks for a failed refresh, the exact 36-hour boundary and a server with no cached data.

![Example proposal in the scripted Northwind project](../assets/idea-plan.png)

Choose **Create tasks** for a manual first run. Verify the cards in **Linked tasks**, open the first one and review its instructions. Start it manually and run the checks from section 5 before accepting the changes. Reopen the idea to follow progress and plan another iteration. When you want automatic starts, **Create tasks and start** enables scheduling for all eligible projects.

The image above illustrates the same controls with the scripted Northwind sample. Your Codex session will generate its own proposal.

## 10. Carry design decisions into the next task

Open the currency project and press **Ctrl+Shift+M**. In **Overview**, describe the flow from the ECB feed through the background service and immutable cache to the MCP tool. Keep the stack and coding conventions consistent with the checkout.

1. In **Decisions**, add *Keep the last successful snapshot*. Explain that a failed refresh must preserve the previous rates and timestamp so clients can keep working offline.
2. In **Completed work**, find the background service card. Check its summary against the final answer. Remove local paths or anything private. Leave summary sharing off until you have checked what will be sent.
3. In **Context preview**, enter *Report when a cached rate is stale*. Choose **Refresh preview**. Verify that the decision appears. Enable sharing only if desired and compare the preview again.
4. Save the draft, open **New idea** and discuss adding freshness information. When you change a design, retire the old decision before recording its replacement.

See the [project memory screenshots](../README.md#project-memory-and-context). These images use the Northwind sample.

## 11. Run, check and package a prototype

Suppose you want a small status page for the currency service before connecting it to live data. Use a disposable checkout or **New repository**. This exercise uses the static web template, Python 3 available as `python`, and the WebView2 Runtime. It works without a Codex turn until you submit feedback.

1. Press **F5** and choose **Templates → Static web app**. Set the folder to `RateStatus`. Change the heading to `Currency rates` and the paragraph to `Waiting for first refresh`. Choose **Create files and prepare run**. Inspect the new folder in **Explorer**. Use **Refresh files** if the tree was already open.
2. In **Run**, check the folder and command. Use a free port, for example 8000, and set the matching URL to `http://127.0.0.1:8000/`. Keep the server bound to the loopback interface. Save the profile for next time.
3. In **Checks**, replace the scenario with the steps below and choose **Save scenario**.

   ```text
   exists main
   text Currency rates
   text Waiting for first refresh
   ```

4. Return to **Run** and select **Run + check**. Review the prompt. After the page loads, expect three passes. Replace the last check with `text Updated today` and use **Run checks**. The static page should fail this check. **Review with AI** puts the results and screenshot in **Feedback**.
5. Mark the status area with a rectangle. Ask for the change below, review the screenshot and choose **New task**. Selkie opens the editor. Set permissions, checks and workflow before saving. To give feedback on a reviewed card, select that card before opening the workspace and choose **Request changes**. Only send the draft once the contents look right.

   > Show the time of the last successful rate refresh. Keep the waiting state until the first success. Never show a fresh timestamp after an outage. Include a deterministic fixture for each state.

6. Stop the service and run the changed checkout. For isolated work, select the task checkout before launch. Replace the demonstration failure with the actual expected timestamp from your fixture. Run the checks again and inspect desktop and mobile layouts in **Preview**.
7. For the one-file static prototype, scan `RateStatus` in **Delivery**. For a compiled .NET service, publish to a dedicated folder first, for example with `dotnet publish path/to/App.csproj -c Release -o publish`, then scan `publish`. Review settings files and remove credentials, logs and local data.
8. Generate and edit the notes. Specify prerequisites and the exact launch command. Choose a stable version, then create the local release outside the build folder. Verify both files against `SHA256SUMS.txt` and test the extracted ZIP before handing it to someone else.

The [workspace screenshots](../README.md#run-and-preview) show a separate Northwind sample. These checks cover browser behavior. Keep backend tests and Git review enabled for the actual rates service.
