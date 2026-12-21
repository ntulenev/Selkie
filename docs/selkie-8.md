# A local prototype in Selkie 8

Use this walkthrough to build a small orders API, test an endpoint and compare two dashboards on one Windows PC. Install Git, sign in with Codex and install the .NET 10 SDK. The starter can build and run without an agent. Sending a coding request or running a card uses your Codex account.

## Start with a working repository

1. Open **New project**, choose to create a repository, select its parent directory and enter a new folder name such as `StoreOrders`.
2. Select **Set up project…** and choose **.NET Minimal API · xUnit**. Enter a goal such as “Show a store manager the daily order total in their chosen currency.” Keep secrets out of the goal. Selkie writes it into `AGENTS.md` in the initial commit.
3. Choose **SQLite** for a small first version. Leave authentication off for this local exercise. Enable the React option if you want to compare dashboards later. Optionally select **Save as…** to reuse these settings on this PC.
4. Keep **Create dependent cards** enabled. Select the build and test option to check the starter before the project appears. This can download dependencies. Choose **Apply**, review the main language and save the project.

![Configuring the starter, optional services and follow-up work](../assets/setup.png)

The screenshot shows the PostgreSQL, JWT and React options. Use SQLite and leave authentication off for this example.

The initial commit contains runnable code, a test, commands and the project brief. The queue starts paused when you request cards. Review the first use case, storage, optional authentication and client, then the final verification card. Architecture and feature choices guide that work. The starter itself provides a minimal example. Resume the queue and start scheduling when ready. With isolated branches, review and integrate each dependency before its successor starts.

For a different stack, choose .NET Console, Java with Maven, Node.js, Python, Go or Rust. Install the relevant tools first. The Python starter needs pytest in the selected Python environment. [Language profiles](language-profiles.md) explains how to adjust commands. To start from scratch instead, choose **Use empty repository**.

## Run the application and its dependencies

Open **Run** from the board. The checkout selector determines where commands run. Use **Services → Prepare profiles…** to review suggested launch commands and port settings. Existing names are skipped. Inspect each saved profile in **Run**. Use **Choose free port** if a port is busy and confirm that the application honors the suggested variable. Remove one-shot commands from the service group.

**Restore dependencies…** runs the listed commands after confirmation. Only run commands from trusted projects. **Start environment** follows the configured dependencies. Check the service log and use **Restart failed**, **Restart all** or **Stop environment** as needed.

For PostgreSQL or SQL Server you can request a local `compose.yaml` at setup. Install Docker Compose separately and supply `DB_PASSWORD` outside Git. For SQL Server review the license and set `ACCEPT_EULA` if you agree. Check the database port and readiness before running migrations.

## Work alongside a coding session

Click **Coding chat**, select a card or type a new request. For example, “Return the order total for a given store and date. Add tests for an empty day and a day with two orders.” **New session** creates a task and requests a run. Open the board for approval requests. **Continue** sends changes to a review with a resumable thread. **Stop** targets the selected task.

![Coding chat beside the source explorer](../assets/coding.png)

- Select code in **Explorer** and choose **Quote selection**. Check what will be sent before starting the session.
- Use **Draft card** for follow-up work. Edit the feedback before choosing **New task**.
- Under **Changes**, select **Inspect** and check the branch and file patch. **Commit file** and **Revert file** require an isolated task in review and explicit confirmation. Reverting discards unstaged edits to a tracked source file. Reinspect if the checkout changes.
- The session controls select a board task. Check the Studio checkout separately before running commands. **Tools → PowerShell terminals…** opens independent Windows PowerShell tabs in that checkout. Each tab retains variables and accepts one noninteractive command at a time. Closing it ends the shell.

## Verify the result

1. In **HTTP & MCP**, save a request against your endpoint. For service-backed acceptance tests, enable **Start services for tests** and optionally **Fail on runtime errors**. The latter checks for early exits and recognized error messages during the verification run.
2. Try **Services → Diagnose** after an error. Read the draft in Coding chat. It summarizes recognized failures and source locations. You decide whether to send it. Automatic correction still depends on the configured workflow and its limits.
3. In **Preview**, switch viewport sizes. Select **Pick element** and click a control within 20 seconds to capture its position and identifying attributes. **Layout** checks for likely clipping or covered controls. Review the screenshot and page data before sharing feedback.
4. In **Checks**, try `visible button` or a more specific CSS selector. The check looks at the control bounds and whether another element covers its center. Inspect the result visually as well.

## Check the data

Use **Tools → Development database…** with a disposable development database. Choose an existing SQLite file or paste a PostgreSQL or SQL Server connection string. Select **Connect**, pick a table and choose **Browse rows** or **Relationships**. A query shows up to 1,000 rows of the first result.

![Browsing example orders from a temporary SQLite database](../assets/database.png)

**Load migration…** and **Draft sample rows** put SQL in the editor. Review it before confirming **Run SQL…**. SQL can modify or delete data. **Snapshot table** holds one table in memory, up to 1,000 rows and an estimated 8 MiB. Schema constraints, identity columns or generated values may prevent a restore. **Restore…** deletes its current rows and reinserts captured values in a transaction. Triggers and cascades can affect other tables. Keep a separate database backup. Closing the window or reconnecting discards the snapshot.

## Compare two designs

Pause scheduling, enable isolated Git worktrees and turn off automatic commits and merges. Open **Tools → Experiments…**. Enter the shared goal and two to five distinct lines, such as “Compact table” and “Cards with trend indicators”. Choose **Queue alternatives**, then start the cards on the board.

![Planning alternatives for a shared goal](../assets/experiments.png)

Reopen **Experiments** and use **Open in Studio** to try each started variant. Verify the proposed command and port. Use **Inspect changes** and review the pending files before committing. **Merge winner…** integrates the chosen branch and accepts the card after Git checks. **Retire…** requires a clean integrated checkout. Unmerged alternatives stay available for manual review.

## Pick up tomorrow

- The board remembers recent projects and task selections. Check **Today** for activity. Terminal processes and approval grants are session-specific.
- Press **Ctrl+K**, enter a phrase and press **Ctrl+Enter** to include tasks, logs, project conversations and code. Prefix the phrase with `#` for code only. Source search checks up to 1,200 candidate files and returns up to 60 matches.
- Open **Local storage and shortcuts** from the palette to inspect checkout sizes and assign **Ctrl+Alt** plus a letter.
- Under **Project memory → Suggestions**, refresh local keyword matches from accepted summaries. Edit a suggestion and draft a decision, standard or personal note. Check the context preview before saving. Excluded outcomes stay out of suggestions.
