<p align="center">
  <img src="assets/selkie.png" width="260" alt="Selkie — AI orchestration">
</p>

# Selkie

Selkie is a local-first Windows Kanban board for coding tasks. Start with an idea or an existing Git repository, turn a plan into tasks and run them with your signed-in Codex CLI. Review Git changes, run a prototype, test it in a browser and package a local release from the same board.

**Stable · v10.9.5 · Windows x64** · [Daily development guide](docs/selkie-9.md) · [Local prototype walkthrough](docs/selkie-8.md) · [Language profiles](docs/language-profiles.md) · [Local workflow in 6.0](docs/selkie-6.md) · [Install](#install-and-update) · [New project](#start-a-project) · [New idea](#discuss-a-new-idea) · [Run and preview](#run-and-preview) · [Project memory](#project-memory-and-context) · [Git history](#browse-git-history) · [Project tools](#project-tools) · [.NET developer guide](docs/developer-guide.md) · [Screenshots](#desktop-walkthrough) · [Changelog](CHANGELOG.md) · [MIT license](LICENSE)

![Selkie running a task in the Northwind sample project](assets/board.png)

## From a task to a running application

Open **Activity** to find yesterday’s task, conversation, commit or service launch. In **Run & preview → Explorer**, edit a small change and save it in the chosen checkout. **Tools → Launch prototype…** restores dependencies, starts the environment and opens the preview after you review the commands. [Walk through a local change and replay a failing check](docs/selkie-9.md).

| Project activity | Source editor |
| --- | --- |
| [![Latest events in the sample project](assets/activity.png)](assets/activity.png) | [![Editing a .NET endpoint](assets/source-editor.png)](assets/source-editor.png) |

## Build a prototype on one PC

[Follow the Selkie 8 walkthrough](docs/selkie-8.md) to create a tested starter, turn your brief into a paused queue and compare designs in separate Git worktrees. Open **Run & preview → Coding chat** to work beside your source. Use **Tools** to open PowerShell tabs, browse a development database or compare experiments.

| Set up a new project | Work beside the code |
| --- | --- |
| [![Starter configuration](assets/setup.png)](assets/setup.png) | [![Studio coding chat](assets/coding.png)](assets/coding.png) |

## Choose the language of your project

Select **Main language** in **New project** or **Project settings**. The default is **.NET**. Select **Java**, **Node.js**, **Python**, **Rust**, **Go** or **Custom** to change the tools Selkie uses. **Configure…** suggests toolchains from the repository and lets you review commands for each component. [Walk through a Java API and a TypeScript frontend](docs/language-profiles.md).

[![Maven commands for a Java project](assets/profiles.png)](assets/profiles.png)

## One machine, from idea to working prototype

Use **Ctrl+Shift+C** to reopen project chat. Describe your prototype and turn a reply into a draft card or an editable plan. **Run plan** shows the selected tasks, how many have a Full access grant, shared files and session history. Check the boxes to change the selection. A token limit of **0** means unlimited. **Resume last run** keeps the original token allowance and asks before retrying interrupted work.

Under **Run & preview**, save a service group and test it with HTTP, MCP and browser assertions. You can arm those checks for the current desktop session. Under **Data & diagnostics**, set local hours, worker limits, daily token thresholds and optional backups. [Try the currency server walkthrough](docs/selkie-6.md).

## From a plan to a release

Use **Ctrl+Shift+R** to run selected cards with a shared token budget. Use **Ctrl+Shift+A** to survey a repository or prepare a question for the architect. **Git checkpoints** let you compare attempts and try an earlier committed version on a separate branch.

| Run a plan | Inspect an MCP tool |
| --- | --- |
| [![Plan monitor](assets/run-plan.png)](assets/run-plan.png) | [![Sample MCP response](assets/inspector.png)](assets/inspector.png) |

Follow the [Selkie 5 walkthrough](docs/selkie-5.md) to inspect a local API, compare screenshots and prepare a versioned .NET release. The sample inspector shows a staged response from the currency lab.

## Install and update

Windows x64 builds are self-contained. Install Git for Windows and the native Codex CLI, then sign in with `codex login`. For the installer use **Selkie-win-Setup.exe**. For a portable copy extract **Selkie-win-Portable.zip** and launch **Selkie.exe** from its root. Keep the entire folder intact. Both use the same local data directory. Close older versions before switching.

Check the SHA-256 digest of your download against `SHA256SUMS.txt`. Windows may warn about the unsigned publisher. Build the installer and portable package from the release checkout with the .NET 10 SDK and PowerShell 7 using `./build/Package-Windows.ps1`. The output is under `artifacts/releases/10.9.5`.

[Back up your data](docs/release.md#before-upgrading) before switching versions. Selkie 10 keeps SQLite schema 7 and adds local review drafts. See the [upgrade and rollback notes](docs/release.md#upgrading-from-971-to-1000) before opening this workspace in an older version. Older schema 6 boards upgrade automatically. It saves a database copy before migration. Daily usage now survives task deletion. It validates settings, idea history, prerequisites and managed screenshot contents before accepting a restore. During database writes, the board keeps displaying the last committed state.

Choose **Check for updates** from the tray menu, or opt into background downloads in **App settings**. Packaged copies check the public GitHub release feed for newer stable versions. A downloaded update applies on the next launch. Local development builds do not update themselves. See [release and recovery instructions](docs/release.md).

## Build a real .NET app

Follow the [step-by-step developer guide](docs/developer-guide.md) to create an ASP.NET Core MCP server with live ECB rates. Start from a clean Git folder, queue four dependent cards, inspect the actual review checkpoints and call the finished tool from PowerShell.

[![All four currency tasks accepted on the isolated Selkie board](docs/images/rates-done4.png)](docs/developer-guide.md)

## Desktop walkthrough

The screenshots follow a sample task through the WPF app. A scripted agent supplies the commands, results and usage data. The Git review uses example changes and a simulated pull request. Click any screenshot to enlarge it.

### Find your way around the board

Use the title bar to switch the scheduler on or off for **all projects**. Press **Ctrl+K** to see recent commands, tasks and projects. Type a title or a few letters in order, such as `gthst` for Git history. Exact matches come first. The list includes tasks in this project and recently opened cards from other projects. Use **↑**, **↓** and **Enter** to open a result, or **Esc** to leave. **Ctrl+Enter** searches saved tasks and logs across projects, including archived tasks.

| Where | What you can do |
| --- | --- |
| **•••** beside the project name | Pause or resume this project, open **Project tools** or change **Project settings** |
| Arrow beside **New task** | Create a **Quick task**, discuss a **New idea** or **Plan with Codex** |
| Sidebar | Switch projects, return to **Board**, open **Memory**, browse **Git history** or open the developer **Workspace** |
| **Settings** at the bottom of the sidebar | Open **App settings**, **Agents & workflows**, **Workflow designer** or **Reset layout** |
| **•••** beside the task title | Find secondary actions such as Edit, Duplicate, Move up, Archive or Delete when available |

### Capture a task quickly

Press **Ctrl+Alt+N** or choose **Quick task** from the arrow beside **New task**. Enter a title and optional description. The card uses the project workflow, model and reasoning defaults, normal priority and no Full access grant. Press **Ctrl+Enter** to create it. If scheduling is enabled, eligible cards can start immediately.

Choose **More options** to edit the same draft with instructions, attachments, permissions and dependencies visible. A pasted screenshot or an existing draft opens the full editor for review. **Esc** keeps your draft.

[![Quick task with a title and short description](assets/quick-task.png)](assets/quick-task.png)

### Follow the queue

A waiting card shows the current reason for an automatic hold. Hover over the card or select it to read the full reason. Check the named prerequisites in **Summary**, review pending work or resume the project as appropriate. Automatic scheduling and manual starts have separate rules.

Press **F8** or choose **Next item** beside the inspector tabs to cycle through pending approvals, questions, failures and reviews in the Home list. The tooltip names the destination project and task. Send or clear a typed answer first. Switching never approves, retries or accepts an item.

In a narrow window, choose a stage above the cards to see its tasks. Search results take you to the card’s stage. If you browse another stage while the details stay open, choose **Show card** to return to the selection. Use the menu at the top left to reopen the project list. Widen the window to restore all five columns and your usual sidebar setting.

| Task review at 960 × 600 | Task editor at 960 × 600 |
| --- | --- |
| [![Compact board with Review selected](assets/compact-board.png)](assets/compact-board.png) | [![Task editor with access and draft actions visible](assets/compact-editor.png)](assets/compact-editor.png) |

| Idea with an attachment at 960 × 600 | MCP request at 960 × 600 |
| --- | --- |
| [![Reading the discussion with an image attached](assets/compact-idea.png)](assets/compact-idea.png) | [![Editing JSON arguments in the compact request editor](assets/compact-inspector.png)](assets/compact-inspector.png) |

Select a card to read its **Summary**. Use **Changes** to inspect file paths and open **Review diff** for the full review. **Conversation** shows the exchange with the agent. **Log** shows execution events. Choose **Pin log** to follow output beside the other tabs. Questions and approval requests stay visible as you switch tabs.

**Resume a review.** Open a task in Review, expand **Conversation**, type a follow-up and paste a screenshot with Ctrl+V. Switch tasks or close Selkie normally. When you return, the draft is still attached to that task. Check the warning if a newer attempt has run. Choose **Send changes** to submit or **Discard draft** to remove the draft.

**Read long output.** Scroll up in a live log or terminal to pause following new lines. In a task log, Selkie keeps the same event in view and preserves selected text while the event remains on the page. Clear the selection and scroll back to the bottom to resume. In a long form, keep scrolling past the edge of a field to move the surrounding panel. Use Shift+wheel for horizontal movement where available. Selkie respects the Windows wheel and animation settings.

| Search and commands | Pinned execution log |
| --- | --- |
| [![Find commands with Ctrl+K](assets/search.png)](assets/search.png) | [![Task summary with a resizable live log](assets/pinned-log.png)](assets/pinned-log.png) |

### Start a project

Choose **New project** on the welcome screen, press **Ctrl+Shift+N** or use **+** above the project list.

- **Open existing** registers a local checkout or a linked worktree. Select the repository root.
- **New repository** creates a fresh subfolder under the parent you choose. Its name comes from the project name. Selkie initializes Git with one empty commit on `main` using the identity `Selkie <selkie@localhost>` for that commit only. It leaves existing folders untouched and creates no remote. Use **New idea** or **New task** on the empty board to begin.
- **From idea** creates the same checkout and saves your starting text. **Create and discuss** opens the read-only architect with the message ready to edit. Only sending or generating a plan starts a Codex turn.

![Creating a new Northwind repository from an idea](assets/new-project.png)

Set the stack, project instructions, model, effort and maximum access. Choose whether tasks work directly in the checkout or in isolated worktrees with a branch pattern. A default workflow applies to new tasks and direct plans. Ideas can also suggest a different workflow for a row. Existing tasks keep their saved choices.

Expand **Reusable standards and skills** to save a named combination of stack, standards and comma-separated Codex skills. Loading a preset replaces those three fields. Each listed skill must be enabled and uniquely identifiable in the local Codex installation. Settings stay in Selkie and are sent with applicable agent turns. The new Git repository starts empty.

### Monitor all projects

Choose **Home** above Projects to see active work, queue counts and project progress. **Needs attention** collects outstanding questions, approval requests, failures and reviews. Answer or decide on a single request here. Choose **Open task** for the full conversation and controls. Opening a task clears its unread badge. The request stays on Overview until resolved.

[![Overview showing two repositories, an active task and three requests](assets/overview.png)](assets/overview.png)

Selkie opens Overview on the first launch with existing projects, then remembers the last board or Overview. With no projects it starts on the repository setup screen.

### Design a visual workflow

Open **Settings → Workflow designer**. Start with **Simple implementation** or **Parallel review**, choose **Copy**, and give the template a unique name. Drag an operation from the palette to add it. Move a node by dragging its body. Drag a teal output to another node for success, or an orange output for a failure or declined decision. Select a source and click an outgoing connection to remove it. Click the zoom percentage to fit the graph.

[![Visual editor with parallel review and a bounded correction loop](assets/designer.png)](assets/designer.png)

| Operation | Behavior |
| --- | --- |
| Start, Implement, Finish | Use exactly one of each. Implement retains the primary conversation. Finish submits the result for human review. |
| Agent, Check | Agent performs a role. A read-only Check returns a structured verdict that determines the route. |
| Parallel, Join | Connect two to six read-only Agent or Check nodes to the same Join. All branches receive the same prior context. Join waits for every answer and follows its failure route if any check fails. Interactive requests in parallel branches stop the attempt. |
| Approval, Release | Approval waits for an explicit decision. Release requires a direct approval success connection and produces read-only preparation notes. |
| Build, Test | Run the selected language profile commands on the host. Enable the corresponding checks in trusted project settings first. Remaining project checks run before Finish. |

Use **Validate** to check routes and permissions, then **Save**. Success links must be acyclic. A failure route consumes one retry at its source and one from the workflow budget. The remaining agent turns must cover the entire next successful pass. Missing routes and exhausted budgets stop the attempt.

Choose **Graph** under **New task → Workflow or agent**. **View flow** on the task displays progress from the execution history. Return to the board to answer a pending approval.

[![Workflow waiting for a human decision](assets/progress.png)](assets/progress.png)

**Export** saves the template with the selected profile snapshots, instructions and skills. Review these fields before sharing. **Import** opens one JSON or YAML document up to 1 MiB as a draft. Review imported instructions and permissions before saving. Templates carry no task grants. Changes to shared profiles require reselecting the updated profile in an existing graph.

### Configure agents and workflows

Open **Settings → Agents & workflows**. Select a profile on the left, choose **Copy** to make a variation, then assign it to a stage on the right. **Save library** updates the shared profiles. Each saved task, draft and template keeps a copy of the selected settings.

[![Agent profiles and the Feature delivery workflow](assets/agents.png)](assets/agents.png)

In **New task → Workflow or agent**, choose **Standard task** for the usual single-agent run, one named agent for a focused task, or a workflow. **Implement and review** pairs a developer with a read-only reviewer. **Feature delivery** starts with a plan, asks for approval, runs implementation, review and QA, then asks before preparing release notes. Assign **Documentation** to include a writing step before review. Use **Skip** to omit optional steps.

- Each role can override the task model and effort. Blank choices inherit task and project defaults. Enter exact enabled Codex skill names separated by commas. A missing or ambiguous skill stops that role.
- Planning, review, QA and release preparation run read-only. Writing roles request workspace access with human approvals. Unrestricted access requires both **Workspace · allow task full access** on the profile and **Full access for this task**. Changing the workflow clears the grant.
- Review and QA return a pass or a failure with findings. A failed check sends feedback to the developer and repeats the checks. Enable project **Build** or **Test** only for trusted repositories. These commands run on the host on each applicable pass. QA inspects available evidence and does not enable host commands. The separate project review remains advisory.
- Corrections, total agent turns and elapsed minutes are limited per attempt. Waiting for approval counts toward elapsed time. The independent project review costs an extra turn. Selkie stops before a round that cannot fit. A decline, invalid verdict or exhausted budget leaves the task **Blocked**. **Retry** opens another attempt and can reuse completed role results in an unchanged isolated checkout. A fresh start ignores checkpoints.
- **Conversation** and **History** show role changes and verdicts. Successful workflows end in **Review**. Release preparation drafts notes and recommends a version. Publishing and marking work done remain manual.

### Set up and run a task

| [Connect a repository](assets/welcome.png) | Set project defaults | Queue a task |
| --- | --- | --- |
| [![Welcome screen](assets/welcome.png)](assets/welcome.png) | [![Repository and default model](assets/project.png)](assets/project.png) | [![New task and priority](assets/editor.png)](assets/editor.png) |

| Inspect an approval request | Review the result | Close details and return to the board |
| --- | --- | --- |
| [![Approve or decline a database update](assets/approval.png)](assets/approval.png) | [![Task summary ready for review](assets/review.png)](assets/review.png) | [![Full board after marking the task done](assets/lanes.png)](assets/lanes.png) |

Select a task and click the diagonal arrows beside its title or above the execution log. Switch tabs to compare the instructions, result and live output. Press **Esc** or choose **Exit fullscreen** to return to the same card.

| Read task details fullscreen | Follow the live execution log |
| --- | --- |
| [![Task description, agent instructions and result](assets/details.png)](assets/details.png) | [![Full execution log with commands and responses](assets/log.png)](assets/log.png) |

### Continue a conversation

Choose **Request changes** on a reviewed card. Write your feedback and choose **Send changes** to start a new turn on the saved Codex thread. The project needs an idle slot. The existing Full access setting still applies. Use **Reopen** on a Done card to return it to Review without starting work. The **Conversation** tab streams replies and groups command output into expandable rows. Select **Copy code** on a fenced snippet. Local Markdown links open a read-only text preview for regular files up to 1 MiB inside the task checkout. The board and fullscreen reader format headings, lists, pipe tables and code. Responses over 131,072 characters stay selectable as plain text. When you select an HTTP or HTTPS link, check the address and confirm before opening it in your browser. The reader does not load remote images.

If a review draft cannot be saved, keep Selkie open and check the warning for the cause. Selkie retries automatically and clears the warning once the latest edit is saved. Removing a screenshot keeps the saved copy available for recovery until the change reaches disk.

[![Reviewing a follow-up in the same conversation](assets/conversation.png)](assets/conversation.png)

### Inspect an attempt

Open **History** in the fullscreen reader and choose an attempt. Switch between its timeline, messages and raw log. The timeline includes commands, reported file paths, human decisions and checks. **Current changes** always shows the live checkout. Previous attempts have no saved Git patch.

[![History with a selected attempt, token breakdown and verification events](assets/history.png)](assets/history.png)

**Task details** shows total task usage. **History** shows the selected attempt's input, cached input, output and reasoning tokens. Cached and reasoning counts are included in other totals. Missing counters or a missing baseline on a resumed thread can leave usage unavailable or partial. Workflow totals include reported counters for all role turns, including any independent project review. Planning proposals and advisory reviews on standard tasks are excluded.

Overview and task details show the last account limits supplied during execution, with reset times in local time when available. Selkie does not estimate costs.

### Run and preview

Choose **Run & preview** in the sidebar, **Run app** above the board or press **F5**. Select the project or the selected task's isolated checkout. Review a language profile, a detected project or a Docker Compose command, or enter your own PowerShell command. Set a relative folder, optional loopback URL and environment. Use a unique profile name for each service. Saved values are plain text in the workspace, including backups. Keep secrets out.

**Run** executes on Windows outside the agent sandbox. Trust the checkout, scripts and environment first. Keep each service in the foreground. Stop terminates the process tree and then runs the optional cleanup command. Services remain active when you close the workspace. When services are running or armed, **Stop services** appears in the title bar. It stops services across projects and disarms automatic runs after confirmation.

Choose **Run** to start a profile. While it runs, choose **Restart** or **Stop**. Once output appears, use **Next exception** or **Explain error**. Open **More** to draft a fix task or copy diagnostics.

Auto-run is off by default. Arming a profile for this session stops it when Selkie observes implementation starting in that checkout and runs it when work reaches Review or goes straight to Done. Polling is best effort. Use manual Stop before builds that require exclusive file access.

**Preview** opens detected loopback endpoints in WebView2. Sites may load external resources. Choose a viewport, capture a page, or paste a native app screenshot into **Feedback**. Drag arrows or rectangles, describe the change and choose **Request changes** or **New task**. Error actions prepare editable diagnostics. Redact logs and command arguments before submitting.

![Run configurations in the Northwind workspace](assets/run.png)

### Explore project files

In **Run & preview → Explorer**, filter by relative path, open a UTF-8 file up to 1 MiB and select code. **Explain selection** or **Modify selection** creates a local Feedback draft with the path, line range and selected text. Add your goal and review the draft before sending it. Scans skip links and common build folders and stop at 10,000 entries. The tree displays the first 500 matches.

![Selecting code for a task draft](assets/explorer.png)

### Prototype templates

In **Run & preview → Templates**, choose a .NET API, Java, Node.js, Python, Go or Rust starter, a console utility or a static web app. Edit the code, launch command and architecture. Save under a unique name to reuse it across projects. **Create files and prepare run** writes to a new child folder in the selected checkout. Review the command before running. **Review in Project memory** prepares a separate update to stack, conventions and architecture. Save memory to apply it.

![An editable .NET starter](assets/templates.png)

### Browser acceptance checks

Load a trusted local page in **Preview**. In **Checks**, enter one operation per line, for example `exists main`, `fill #name|Selkie`, `click #go` and `text Welcome`. Save a scenario per project. Review every step before running against disposable test data. These steps can change the application. The run stops at the first failure and captures the final page. **Review with AI** prepares a draft containing results and a screenshot. **Draft scenario with AI** prepares a request for a test plan that you can review and paste here.

![A live browser check on a temporary customer lookup page](assets/checks.png)

### Prototype delivery

Use **Run & preview → Delivery** after building into a dedicated folder such as `dist` or `publish`. Scan the files, review their contents and remove secrets. Common private file extensions and dotfiles block export. Links are skipped. The list is checked again on export. **Generate notes** uses the project stack and recent completed task titles. Edit the Markdown and add run steps. Pick a stable version and destination. Each new version creates a folder with a ZIP, README and SHA-256 digests. Nothing is uploaded or tagged.

![Reviewing the release version and README](assets/delivery.png)

### Run and check a prototype

Choose **Run + check** on a profile with an explicit loopback URL. Review the Windows commands and browser steps. Selkie restarts this service, waits for the endpoint and a successful page load, runs the checks and captures the result. Use a dedicated free port. Check that the URL belongs to your app. The footer shows progress through the checks. Choose **Cancel checks** to skip the remaining steps. Commands already started can finish, and the service stays available for inspection. Select **Stop** when finished. See the [walkthrough](docs/developer-guide.md#11-run-check-and-package-a-prototype).

### Developer workspace

[![Developer workspace with a task snapshot](assets/workspace.png)](docs/developer-guide.md#8-run-a-supervised-release-in-30)

Open a project and use **Ctrl+Shift+P** or **Workspace** in the sidebar. Filter the list, then open multiple task snapshots, a local application preview or PowerShell. Commands execute directly on Windows at the project root with a fresh process for each submission. Closing a tab stops its command. Preview requires WebView2 Runtime and permits loopback HTTP and HTTPS navigation. Use trusted applications only. Pages can load external resources.

Switch to light colors or hide the Overview count widgets for the next launch. The fullscreen reader also formats Markdown results. Simple Mermaid flowchart lines containing `-->` render as connected labels above the original diagram source.

**Project tools → Usage and delivery trends** compares today and yesterday, the last seven local days and the preceding seven. Counts are based on retained provider reports. Model names reflect requests. Extra attempts include follow-ups. A project token budget of zero disables the stop. A positive budget cancels the attempt when observed incremental totals reach it. Missing or delayed reports and unknown baselines can cause overshoot. This is not a billing limit.

### Workspace shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl+1 | Open Overview |
| F5 | Run and preview |
| Ctrl+Shift+P | Open the developer workspace |
| Ctrl+K | Find a command, project or task |
| Ctrl+Enter in search | Search all projects and logs |
| Ctrl+Shift+R | Run a selected plan |
| Ctrl+Shift+A | Ask project and inspect dependencies |
| Ctrl+Shift+M | Edit and preview project memory |
| Ctrl+Shift+G | Browse Git history for this project |
| Ctrl+Shift+N | Open the project creator |
| Ctrl+I | Start an idea or reopen a saved discussion |
| Ctrl+Enter | Send a message in the idea discussion |
| Ctrl+N | Create a task on the current board |
| Ctrl+Alt+N | Open Quick task with project defaults |
| Ctrl+Enter in Quick task | Create the card |
| F8 | Go to the next item needing attention across projects |
| Ctrl+V | Paste a screenshot in a task, follow-up or idea discussion |
| F11 | Open the selected task fullscreen or return to its board |
| Esc | Close search or exit fullscreen |

Drag the sidebar edge or the horizontal and vertical dividers to resize the board, details and log. Selkie saves the sizes locally. Choose **Settings → Reset layout** to restore the defaults.

### Recovery

- After interruption, retry an isolated workflow. Selkie checks Git state and project inputs before reusing completed sequential role output. Reviews, compilation, tests and approvals run again. Parallel groups, attachments, Full access and large outputs are excluded. Ignored files and external services are outside the fingerprint. Start fresh if those change.
- An optional project idle limit stops silent work after 10, 30 or 60 minutes. Independent review activity resets this timer. Waiting for your answer and running verification are excluded. Use **Retry** after checking the log.
- Automatic starts wait when Codex reports a fully used account window with a future reset. The queue checks again at the reset, while manual starts remain available. This depends on live reports in the current session.
- **Project tools** rechecks a sandbox warning once after five seconds.

### Control a queue and get notified

- Longer operations show an activity indicator and a description. Windows reduced motion and high contrast settings suppress the animation. If a running task produces no output for five minutes, select **Open log** to inspect the latest events. **Waiting for approval** means the task needs a decision. **Approve once** applies to the displayed request.
- **Pause project** lets the current task finish and holds automatic starts in that project. **Start task** still runs a selected task manually. **Pause scheduler** does the same across all projects.
- Enable **Wait for review** in project settings to hold the queue while any card is in Review. Accept the remaining results to release the queue. These project preferences survive restarts.
- Select a task to see its current activity and elapsed time. Five minutes of silence triggers a hint. Selkie leaves the task running.
- Right-click the Selkie icon in the Windows notification area for **Hide to tray**, optional **Minimize to tray**, notifications and an extra chime. Double-click to restore. Closing the main window exits the app.
- A notification opens the task unless an editor or modal window is open. The project badge counts unseen requests, failures and results this session. Select the corresponding card to clear it. Windows notification settings can suppress banners.

### Task tools

- **Paste a screenshot** with Ctrl+V and check the thumbnail before saving or sending. Selkie stores pasted PNGs locally beside the workspace. Drafts retain images. A follow-up sends its own screenshots to the resumed thread and keeps them available for retries. Removing references lets Selkie clean up its own images. Files selected from your folders stay untouched.
- **Attach files** accepts up to five local PNG, JPEG or WebP images (4 MiB each) or UTF-8 documents (128 KiB each). The app saves file paths and fingerprints. Keep files available until execution. If contents change, reattach the file. Approved contents go to Codex with the task.
- Task drafts autosave in `board.workspace.json` next to the database. **Close and keep draft** or Esc preserves the form. **Discard draft…** asks before removing it. Open the same editor to recover it. If the task changed or you saved the draft before v10.7.1, review the current title and priority. Hover over the title to read the saved description. Confirm replacement only if you intend to overwrite the current fields. A cleared **Full access** checkbox stays cleared. Click **Save changes** to apply the revocation to the task. Drafts cannot grant new access. Templates and **Duplicate** copy text and role choices without files, Full access grants or conversation history.
- If a prerequisite was deleted while a draft was closed, review the remaining tasks, click **Remove missing links** and select any replacements before saving. Keeping the draft preserves unresolved links.
- Drag a TODO card onto another in the same priority band. Press **Ctrl+K**, type a query and use **Ctrl+Enter** to find tasks by project, priority, status, description or log text. Use **Archive** on a Done card and **Show archived** to restore it. Drag the divider to resize the inspector panes.
- **App settings** controls defaults for new projects, reader size, notifications and tray behavior. Keep the workspace file private alongside the database.

### Browse Git history

Open a project and select **Git history** or press **Ctrl+Shift+G**. The graph follows the local repository, including changes made outside Selkie. Each dot is a commit. Lines connect it to its parents. Ringed dots mark merges. Branch names, remote-tracking references and tags show where those references point locally. Selkie does not fetch from remotes.

![Northwind commit graph with merged branches, changed files and a pricing patch](assets/git-history.png)

- Select **Current branch only** to limit the graph and searches to commits reachable from HEAD. **Load older** appends 200 more rows and preserves the selected commit and patch.
- To search beyond the loaded pages, choose **Message**, **Author**, **Hash** or **Date** above the graph. Enter literal text, an author name or email, at least four leading hexadecimal characters, or a UTC commit date such as `2026-03-08`. Press **Enter** or **Search**. Use **Load older** for more results. **Graph** clears the search and returns to the latest history. Rows show the authored time in your local time zone, which can differ from the UTC commit date.
- **Ctrl+F** jumps to a matching subject, author, branch, tag or hash among the loaded rows. Use the arrows to move between matches.
- Select a commit to inspect 250 changed paths at a time. Use the folder menu to see counts by directory. Enter part of a path and press **Filter** or **Enter** to search the entire commit, including previous names. **×** resets both filters. Use the arrows or **Last** to jump between file pages.
- Select a path to preview its unified diff. Merges compare against the first parent. A **Preview truncated** banner marks the first limit reached at 2,000 lines, 131,072 characters or a 4,096-character line. Use **Copy ID** and `git show <id> -- <path>` in a terminal to inspect the full patch.
- **Working tree changes** loads separately and previews the first 500 pending entries. A slow or unavailable status scan leaves history usable. Press **F5** after commits or branch changes. Closing the window cancels active reads.

The screenshot uses a temporary Git repository with sample commits. Git history is read-only. Use the task review for staging and delivery operations.

See [Git history scale tests](docs/git-history-scale.md) for the large repository fixtures, reproduction steps and limits.

### Review Git changes

Open a task fullscreen and select **Current changes**. The file list separates pending changes from changes already committed on the task branch. Select a file to compare numbered lines with syntax highlighting or switch to **Unified** to copy the patch. A shared checkout shows local changes across the repository. Renames appear as removal plus addition.

[![Side-by-side code review with a line comment, file selection and GitHub controls](assets/diff.png)](assets/diff.png)

- **Choose editor** selects a local Zed, Rider, Visual Studio or VS Code executable. **Open in editor** opens the current file on disk. Choose a trusted installation. Removed files remain available in the diff.
- Select a numbered row, choose **Before** or **After**, type your comment and choose **Add comment**. Selkie saves the path, reviewed revision, line text and note locally. **Draft feedback** appends the notes to the conversation draft. Review them before sending. Notes stay local until you send feedback and remain listed until removed.
- In an isolated task in Review, check pending files and choose **Commit selected** to commit their complete current contents. Previously staged files outside the selection remain staged. Partially staged files show both versions. Resolve them in Git before including them in a commit. **Commit all** includes all pending files, including non-ignored untracked files. Git writes require confirmation and a fresh review.

### Isolated branches and merging

Under **Project settings**, enable **Isolate new tasks in Git worktrees** before allowing multiple workers. The branch template defaults to `feature/selkie-{task-id}`. Try `feature/{task-id}-{title}` for readable names. The identifier is required. The optional title becomes a lowercase slug. Each task retains the name assigned at first launch even after edits and retries.

New worktrees branch from committed HEAD into a sibling `.selkie-worktrees` directory. They isolate files. OS privileges, ports, databases and caches remain shared.

1. Commit the task changes. **Check merge** checks the task tip against the currently checked-out project branch. Both checkouts must be clean. The merge check lists conflicting paths without starting a merge. Choose a resolution preference for overlapping behavior. **Draft resolution request** prepares a follow-up when the task has a Codex thread. Inspect the result, commit any corrections and check again.
2. **Merge into project** checks prerequisites, verifies the reviewed revisions and repeats the conflict check before merging. **Push branch** publishes the reviewed task commit to its branch on origin. It does not publish the project branch.
3. After the branch tip is merged, **Remove worktree** removes a clean task checkout on confirmation. Ignored or untracked files block cleanup. The local branch and task history remain. A subsequent follow-up can reattach the merged branch. Completing or deleting a card never triggers cleanup.

### GitHub pull requests

For a GitHub.com origin, install GitHub CLI (`gh`) and sign in with `gh auth login`. Push the task branch, then use **Create draft PR** and verify the repository, base, head and task title. Selkie checks the pushed revision and reuses an existing open PR for the same branch pair. The draft uses the title and a short generic body. Local notes, prompts and transcripts are not included.

**PR status** requests the latest state, review decision and mergeability on demand. A different remote revision is flagged. Click the repository name after checking status to open the PR. Ordinary local review works without GitHub CLI.

### Discuss a new idea

Open a project and choose **New idea** in the sidebar or press **Ctrl+I**. Describe the smallest prototype you want to try. The architect can read the repository and ask questions. Expand **Architect settings** to choose a read-only profile from **Agents & workflows**, a model and reasoning effort. Escape closes an open picker first. Drag the divider above the message to resize the discussion.

![A discussion about displaying order totals in a customer's currency](assets/idea.png)

Use **Send** to discuss tradeoffs. Paste a screenshot with **Ctrl+V** or attach up to five files per turn. Images can be PNG, JPEG or WebP up to 4 MiB each. UTF-8 text files can be up to 128 KiB. Sending a message or generating a plan uses Codex and shares the attached content. **Save draft** keeps unfinished work local.

Choose **Generate implementation plan** whenever you're ready. Edit titles, descriptions, acceptance criteria and instructions. Set the priority, model, effort and workflow for each task. Add, remove or move rows and use earlier task numbers for prerequisites. **Continue discussion** keeps the draft intact. Generating a replacement plan asks for confirmation.

The architect stays read-only. In **Implementation plan**, check **Full access** beside a trusted task title or select **Grant to all eligible** and uncheck exceptions. The confirmation lists the selected task numbers. Grants apply to those tasks and their retries. Changing a workflow clears its grant. Reopening or regenerating a draft starts with no grants.

![Idea plan with Full access selected for one of three tasks](assets/idea-plan.png)

Choose what happens after creation, then select **Create tasks…** and review the confirmation. The default is **Prepare selected run**.

- **Prepare selected run** saves the cards, pauses this project if scheduling is active and selects the new cards in **Run plan**. Pause the global scheduler before starting the selected batch.
- **Create and hold** adds the cards without starting them. If scheduling is active, Selkie pauses automatic starts for this project. Active tasks continue.
- **Enable global scheduler** resumes this project and enables the global scheduler. Other eligible cards across projects can start too.

Open **Linked tasks** to see progress or jump to a card. Return through **New idea → Saved ideas** to discuss a follow-up and propose another batch. Earlier cards remain linked. If the Codex thread is unavailable, choose **New thread** to continue with recent discussion text.

![One completed task and two pending tasks linked to the idea](assets/idea-tasks.png)

### Plan a sequence

Use **Import Markdown** in the planner to load up to 128 KiB. Check the contents before generation. **Refine proposal** copies the current backlog into the prompt for another pass. A proposal supports up to 50 cards. Group cards by **Milestone / Epic / Feature / Story**. Each card is a subtask.

In **Project tools → Roadmap and dependencies**, select a card and follow **Needs** or **Unlocks** to navigate the graph. Ctrl+click TODO cards to change their group and priority together. A stale selection cancels the entire update.

Choose **New task ▾ → Plan with Codex**, describe the requirements and select **Generate tasks**. This uses a separate read-only Codex turn. Review the titles, acceptance criteria, priorities and model choices. Enter prerequisite numbers separated by commas, referencing earlier rows. Only **Add to queue** creates the tasks. If scheduling is enabled they may start immediately.

[![Editable task plan](assets/planner.png)](assets/planner.png)

Use **Prerequisite tasks** in the editor to link individual cards. Cycles, missing tasks and links across projects are rejected. Prerequisites must be Done before work starts. Merge isolated prerequisites into the project before marking them done. Selkie also checks Git ancestry before starting a dependent task and before merging it. A missing commit or dirty prerequisite blocks execution with a reason. Merge the required work, then retry. An existing dependent worktree must contain the prerequisite commit too. A squash or cherry-pick alone does not establish Git ancestry.

### Verify work

In **Project settings**, choose **Build**, **Test** or both. These commands run directly in the task checkout under your Windows account outside the Codex sandbox. Enable them only for trusted projects. Each check has a 15-minute timeout. A nonzero exit blocks the task and records output in the log. The default .NET profile requests VSTest TRX reports. **Tests** in the log lists passed, failed and skipped counts and up to 20 failures. Enable **Block verification when no executed tests are reported** to require test discovery. See [supported test evidence](docs/language-profiles.md#test-evidence).

**Independent read-only Codex review** uses a separate turn after successful checks. Read its findings in **Conversation** before accepting the work. Findings are advisory and cannot mark a task done. All three options default to off.

### Back up and maintain your board

Find the running version under the Selkie name. Open **App settings → Data & diagnostics** to create a private ZIP, schedule a restore on next launch, change log retention or export a local diagnostic report.

[![Workspace backup and restore, log retention and diagnostics](assets/data.png)](assets/data.png)

The backup includes the board, settings, templates and pasted screenshots still referenced by saved tasks, drafts, follow-ups and idea conversations. Save open edits before creating the backup. Existing ZIPs are unchanged. Keep your Git checkouts, linked worktrees, external attachments and Codex session store separately. [Read the recovery steps](docs/release.md#restore-a-workspace-zip) before replacing data.

Long execution logs show up to 256 events at a time. Use **Older**, **Newer** and **Latest** in the fullscreen reader. Attempt lists and usage totals reflect the current page. By default Selkie keeps all execution history. Optional cleanup removes older commands, command output, verification traces and streamed fragments from Done tasks on startup and daily. Local crash and warning records expire after 14 days. Selkie sends no automatic crash report.

## Project tools

Select a project and open **Project tools** to run environment checks without a model turn. Each task also checks the repository root, writable paths, free space, Git, the configured Codex CLI, local login, Windows sandbox and the tools for enabled project checks before dispatch. Worktrees need a base commit and a writable location. A missing required tool blocks execution. A custom provider may use alternative authentication, so login and sandbox diagnostics are advisory by default. Selkie never grants Full access to bypass an error.

[![Local readiness report with sample tool and sandbox results](assets/tools.png)](assets/tools.png)

The application provides extension points for local checks, pull requests, issue lookup, notifications and environment inspection. Future provider tokens can use Windows Credential Manager. Existing Codex and Git credentials stay with their respective tools.

### Permission limits and automatic fixes

In **Project settings**, choose a maximum Codex access level. **Read-only** limits all roles. **Workspace with approvals** prevents task-level Full access. **Require a working sandbox** blocks failed sandbox probes and disables Full access. Host-side language profile checks still run outside the sandbox.

For trusted projects, choose one or two automatic fixes after a failed build or test. This opts standard tasks into workspace permissions unless explicitly restricted or granted Full access. A fix resumes the original developer thread, sends the tail of check output to Codex and repeats verification. Read-only and Full access turns never trigger this loop. Each correction has a ten-minute deadline and a best-effort cutoff after 32,000 additional reported output tokens. Missing usage events can delay or prevent token enforcement. Workflow budgets remain separate.

### Adaptive collaboration

Enable **Delegate planning** for ordered workflows. A coordinator uses two turns to assign and reconcile one to four parallel read-only investigations across architecture, testing, security and documentation. Reserve three to six additional turns. The developer receives the synthesis. Existing reviews and approvals still apply.

Enable **Choose model and effort** to use an available mini model and low effort for simple tasks. Workflows, dependent cards and descriptions of 800 characters or more use the default model and high effort where supported. Explicit choices take precedence. Parallel worktrees with the same nonempty roadmap path wait for one another. Different stories can still touch the same files, so run merge checks.

### Project memory and context

Choose **Memory** in the sidebar or press **Ctrl+Shift+M**. Describe the architecture, stack, coding conventions and working notes. The stack, conventions and notes are the same fields used in Project settings. Architecture and notes each allow 4,000 characters. Use **Save memory** or **Ctrl+S** to apply the draft to future agent turns.

![Architecture, stack and working conventions for Northwind](assets/memory.png)

In **Decisions**, record a choice and the reason behind it. When a design changes, retire the old decision and add its replacement. Retired entries remain visible with dates. Restore one to use it again, or remove it to delete it on save.

![An active architecture decision and its retired predecessor](assets/memory-decisions.png)

**Completed work** lists Done tasks, including earlier work. Selkie extracts up to three lines of the final result locally, skips fenced code and limits each summary to 480 characters. This uses no additional Codex turns. Search the list, compare a summary with the original answer and edit it, exclude it or restore automatic text. Saving an exclusion clears any custom summary and keeps the original task intact.

![A task summary and its original result](assets/memory-outcomes.png)

**Share accepted task summaries** is off by default. When enabled, Selkie can include task titles and summaries from this project in future prompts. Reopened and deleted tasks are excluded. The other project guidance is shared independently. Review sensitive information before saving. Changing memory cannot remove information already shared in a Codex thread.

**Context preview** uses the current draft. Enter a goal and click **Refresh preview** to see how Selkie selects up to six active decisions and five shared outcomes. Matching words rank first, with more recent work breaking ties. Preview is local. Saving applies the same selection to New idea, Plan with Codex, task execution and reviews. The model also receives the current request and any role-specific instructions.

![Project context preview for a new order feature](assets/memory-preview.png)

In **Project settings**, **Include relevant tracked paths** adds an on-demand index of up to 48 matching source and solution paths. This optional index uses Git names only, excludes hidden directories and limits the path list to about 3,800 characters. No source contents are copied by the indexer.

Choose a card and open **Project tools → Project context preview** to see the saved notes and ranked paths. Planning uses the project root and execution uses the actual task checkout. Saved guidance and enabled context go to Codex. The preview does not require a model turn.

**Include ranked C# symbols** runs Roslyn syntax analysis on up to 400 tracked C# files up to 192 KiB each. Preview names, methods, constructor parameter types and namespace conventions. This is a ranked impact estimate. It does not resolve references across compiled assemblies. Save long-lived architectural decisions in **Project memory**.

**Include accepted follow-up instructions** adds up to three recent corrections from Done tasks sharing title vocabulary with your goal. Check the preview and keep secrets out of feedback. Both options are off by default.

### Local delivery

Project settings can restrict the merge and release branch and require fast-forward merges. Optional **Auto-commit tracked source edits** requires isolated worktrees, build and test. It applies only to first attempts in new worktrees with an unchanged branch tip, and only if all changes are modifications of tracked text source files of supported types. By default, new files, deletions and mixed changes require manual review. Local Git hooks may run. Review the diff before merging.

**Automatic merge** is for trusted projects only. Configure one isolated worker, build and test with required results, auto-commit, a target branch, fast-forward only and no review hold or independent advisory review. Only first attempts without Full access qualify. Selkie rechecks delivery settings and reserves Git before auto-commit. If Git is busy, settings changed or the merge check fails, the result stays in Review with an explanation in the log. The target must still be at the original base and the committed patches must match the pending snapshot. The limit is five source files under `src/` and 32,000 diff characters. New files require separate opt-in. The policy cannot establish semantic safety. Keep it off for sensitive work.

Selkie rechecks the project after merging. Failure pauses the project and leaves the task in Review. Inspect the logged revision and suggested revert command before resuming. Optional cleanup leaves worktrees containing untracked or ignored artifacts in place. No remote write occurs.

For a reviewed isolated task, choose **Current changes → Merge & mark done**. Check the commit and destination in the confirmation dialog. Selkie repeats the merge check, verifies the merged commit and accepts the card before dispatching eligible dependents. If the merge conflicts, the card stays in Review. **Merge into project** still allows you to inspect the result before marking it done yourself. Neither action pushes or removes worktrees.

After tagging a trusted .NET repository, use the [project exporter](build/Export-Project.ps1) from Selkie. For example, run `./build/Export-Project.ps1 -Repository C:\Code\Rates -Project src/Rates.csproj -Output C:\Exports`. It publishes the selected project at the tagged version, includes Markdown release notes and prints a ZIP checksum. This runs build logic on the host.

Pause scheduling, finish reviews and choose **Project tools → Local release**. Select Patch, Minor or Major and preview the next stable version from the highest reachable canonical `vX.Y.Z` tag. The preview includes first-parent commit summaries. Confirming creates an annotated local tag at the reviewed revision. Selkie checks the branch, clean checkout and preview again. This operation does not edit version files, push or publish binaries.

## Run from source

Install the .NET 10 SDK, Git and a native Codex CLI executable with [App Server](https://developers.openai.com/codex/app-server/) support. The desktop app uses your existing Codex login. It needs no separate API key or backend service.

```powershell
codex --version
codex login status
dotnet restore
dotnet run --project src/Selkie.App
```

If needed, run `codex login` first. Selkie looks for `codex` on PATH. If your installation only exposes a PowerShell or npm wrapper, set `$env:SELKIE_CODEX` to the full path of the native `codex.exe` before launching Selkie.

## First board

1. Choose **New project → Open existing** and browse to the root of a local Git checkout. Pick the default model and reasoning effort, or leave **Codex default** selected. Selkie reads the choices from your local Codex login. Use **Refresh models** after switching accounts or providers.
2. Choose **New task** above the board. Write the goal and acceptance criteria in **Description** and working rules in **Agent instructions**. Both fields scroll independently. Set the priority on the right. The model and reasoning menus show inherited values. Changing the model updates the effort choices. Both sets of agent instructions are included. Check the scheduling message and select **Create task**.
3. Select a TODO card and use **↑** or **↓** to change its position within its priority. Urgent work runs first.
4. Choose **Start scheduler** to dispatch work across all projects. Shared checkouts run one task at a time. **Pause scheduler** stops new dispatches and leaves existing sessions running. **Start task** runs one selected task even while paused.
5. Select a card for its transcript. **Blocked** can mean a question, approval, failed turn, technical problem or interruption. Answer or explicitly approve or decline live requests. A waiting task holds the project slot.
6. Use **Stop** to interrupt an attempt. **Retry** resumes its saved thread where available. **New thread** retries without the old conversation. Neither action reverts repository changes.
7. Successful turns enter **Review**. Check the response, local diff and tests, then choose **Mark done**. The scheduler can continue while earlier results await review.

## Full access for one task

For a new task, check **Full access for this task** and save. For an existing card, open **Summary** and choose **Grant full access** or **Revoke full access**. Confirm the change. For an active session, choose **Stop**, wait for it to finish, change access and choose **Retry**. Revoking on a reviewed or completed card keeps the result. The next follow-up starts a fresh thread.

Board badges show the saved task setting. **Default access** uses your configured permissions. Hover over the label to see **Full access off**. **Grant restricted** means a saved grant is limited by the current project or workflow. Select **Home** to open **Overview**. The **Full access grants** list opens granted tasks across projects, including restricted grants.

| Change access on the selected card | Find granted tasks across projects |
| --- | --- |
| [![Board showing the Revoke full access action in Summary](assets/access.png)](assets/access.png) | [![Overview with one saved grant](assets/access-overview.png)](assets/access-overview.png) |

**Use Full access only for a trusted task and checkout.** It requests unrestricted filesystem and network access with no routine command approval prompts. This includes files outside the selected repository. The grant applies to the selected task and its retries, subject to project and role restrictions. Other tasks keep their own settings. Turning it off drops the saved privileged thread from the next attempt. The transcript stays on the board.

Selkie checks the returned session policy before starting a privileged turn. If Codex denies this mode, the task is blocked with an explanation. Agent questions and any explicit server requests still require a human response. See [Codex permissions](https://developers.openai.com/codex/permissions/) for the scope of unrestricted access.

## Data and execution

The desktop creates `%LOCALAPPDATA%\Selkie\board.db` on first launch. It stores projects, tasks, thread IDs, attempts, requests, replies and logs in SQLite. The scheduler starts paused. After a restart, abandoned attempts appear as interrupted and can be retried. Deleting a task deletes its local history. Codex maintains its own session data separately.

Use a trusted checkout and review your local sandbox, permissions and approval policy. Selkie starts `codex app-server --listen stdio://` per agent turn. By default it keeps the configured sandbox and approval policy and requests user review. Project access limits take precedence over a Full access grant. The optional Full access override applies only to the selected session. Selkie never sends an automatic approval reply. Unsupported requests and secret questions stop execution. Normal prompts and logs are stored in plaintext. Keep secrets out of them.

Tasks use the registered checkout or an isolated worktree. Selkie requires confirmation for each Git write in the Current changes tab. It instructs the agent to obtain explicit authorization for these operations. This instruction is not an OS-level restriction. Codex may send task and repository context to its configured provider.

## Architecture

[Layer boundaries, lifecycle rules and compatibility](docs/architecture.md)


| Project | Responsibility |
| --- | --- |
| Selkie.App | WPF views, native dialogs, theme dictionaries, DI and startup validation |
| Selkie.Presentation | Platform-independent MVVM commands, drafts and incremental transcript display |
| Selkie.Models | Project and task identities, normalized checkout paths, lifecycle rules and replies |
| Selkie.Abstractions | Board operations, coding agent, repository probe and storage contracts |
| Selkie.Core | Priority ordering, serialized transitions, cancellation and recovery |
| Selkie.Codex | JSON-RPC over stdio, thread start and resume, events and human responses |
| Selkie.Persistence | Git workspaces, build verification, SQLite value conversions and transactional history |
| Selkie.Tests | Scheduler, restart, protocol and opt-in live tests |
| Selkie.Desktop.Tests | WPF bindings, sample workflow and optional screenshot capture |
| Selkie.Analyzers | Build checks for documentation, type count, field order, loggers, configuration, numeric literals and UI dependencies |

## Verify

```powershell
dotnet build -c Release
dotnet test Selkie.slnx -c Release --no-build
./build/Verify-Rules.ps1
```

The default tests use temporary databases and simulated agents or protocol messages. The rule probe creates and removes temporary C# sources to verify documentation errors in ordinary projects and the exemption in test projects.

For the release checks, run [build/Test-Coverage.ps1](build/Test-Coverage.ps1) in PowerShell 7 on Windows with Python 3 available as `python` and the WebView2 Runtime installed. It builds Release, tests the browser and session lifecycle, and combines both test projects into one report under `artifacts/coverage`. The release requires at least 90% line coverage and 82% branch coverage overall. Each production assembly must also meet its [individual thresholds](build/Assert-Coverage.ps1). The offline Codex fixture uses local processes and consumes no account quota.

To regenerate the gallery on Windows, run the desktop test with an output directory. It uses a temporary SQLite database and a scripted agent. Install Python 3 on PATH as python and the WebView2 Runtime for the optional live browser test. The test starts a temporary loopback site, exercises a successful scenario and an intentional failure, then stops the process. Review the sample PNG files in the new directory before copying them into assets. The currency guide uses separate checkpoints from a real Codex run.

```powershell
$env:SELKIE_BROWSER_TEST = '1'
$env:SELKIE_SCREENSHOTS = (New-Item -ItemType Directory -Path "artifacts/gallery-$([guid]::NewGuid())").FullName
try {
    dotnet test tests/Selkie.Desktop.Tests -c Release
} finally {
    Remove-Item Env:SELKIE_SCREENSHOTS
    Remove-Item Env:SELKIE_BROWSER_TEST
}
```

To run the optional live checks, sign in to Codex first. Model discovery reads the catalogue without starting a turn. The session test uses three real turns in a disposable Git repository and consumes account usage. The test passes a tiny C# program in the prompt, checks its answer, then resumes the same thread in a second process. It also checks read-only planning.

```powershell
$env:SELKIE_LIVE = '1'
try {
    dotnet test tests/Selkie.Tests --filter 'FullyQualifiedName~CodexSmokeTests|FullyQualifiedName~ModelDiscoveryTests'
} finally {
    Remove-Item Env:SELKIE_LIVE
}
```

## Local extensions

In **Project settings**, choose an extra verification preset for trusted repositories. It runs on the host. **Plugin** in the designer runs this project-owned check and can route failures. Imported graphs cannot supply a command. The available presets cover .NET formatting, Go tests, Rust tests and Python unittest discovery.

**Log configured MCP server and tool names** requests the first page of the [Codex App Server tool inventory](https://learn.chatgpt.com/docs/app-server) before a turn. Server configuration stays with Codex. Turn this off if the installed CLI lacks inventory support.

The optional [read-only bridge](build/bridge/selkie.mjs) needs Node 24 and supports schemas 4, 5, 6 and 7. Enable **Share card titles and status** for each project you want to expose. This filter is intended for the bridge. Any program with access to the database can still read it directly.

- From the checkout, run `node build/bridge/selkie.mjs projects` or `node build/bridge/selkie.mjs tasks 0`. Use the next offset for later pages.
- For an [MCP stdio client](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports), launch `node` with the absolute script path and `mcp` as arguments. The [tools](https://modelcontextprotocol.io/specification/2025-06-18/server/tools) are `projects` and `tasks`.
- For REST, set `SELKIE_API_TOKEN` to a private random value of at least 32 characters and run `node build/bridge/selkie.mjs serve`. Use authenticated GET requests to `http://127.0.0.1:47361/tasks?offset=0` or `/projects` with an Authorization Bearer header. Stop the bridge with Ctrl+C. Set `SELKIE_BOARD` to use an alternate database.

## Current limits

- Windows desktop, one local user. Projects can run concurrently. No hosted scheduler.
- Human interaction uses structured App Server requests. Reply to questions in a completed message with **Request changes**. Only command, file-change and permission approvals plus non-secret tool questions are handled.
- Upgrading from versions before 0.3.0 adds a FullAccess flag to existing task rows with a default of off. Back up the database while the app is closed before upgrading.
- Current changes supports text comparisons. Use Git for reviews above 500 changes or two million output characters. Review binary files and resolve conflicts with your local tools.

## Clean local builds of Selkie

From the repository root in PowerShell 7, preview the [cleanup](build/Clean.ps1) before deleting anything. Stop builds, tests, packaging and processes using those outputs first.

| Preview | Selected directories |
| --- | --- |
| `./build/Clean.ps1` | `bin` and `obj` for projects in `Selkie.slnx` |
| `./build/Clean.ps1 -Mode Artifacts` | Standard outputs plus temporary publish directories, packaging copies, test environments and generated screenshot galleries |
| `./build/Clean.ps1 -Mode Deep` | All of the above plus local tool caches and older release packages |

Review the listed paths and size, then repeat the command with `-Apply` to delete them permanently. Deep cleanup keeps the current and latest release folders, introduction videos and guide data. Archive any older installers you need before using Deep. Packages and toolchains may need downloading again. The next `dotnet build` restores dependencies. Run `dotnet restore` first if you use `--no-restore`.
