# Selkie 5.0 for .NET developers

Use a disposable local repository for the first run. The [currency lab](developer-guide.md) has four working cards, test fixtures and a PowerShell MCP client. The steps below use the same project with the new controls.

## Run only the plan you approved

1. Pause the global scheduler and wait for active cards to finish. In **Project settings**, choose your access limit, checks and review requirements. Build and test commands run on Windows. Use trusted projects.
2. Open **New task → Plan with Codex**, import your Markdown and generate the proposal. Set dependencies before you approve it. For the currency lab, the feed depends on the snapshot, the refresh service depends on the feed and the MCP adapter depends on the service.
3. Choose **Stage and run plan**. Staging creates cards. The run starts only after you confirm your selection with **Run selected**. The same action is available on an idea proposal. To assemble a run from existing cards, press **Ctrl+Shift+R**. Click cards to toggle membership.
4. Choose a mode and set a token limit. A limit of zero disables the shared stop. The per-attempt limit in project settings still applies. Usage is based on incremental provider reports. Missing or delayed reports can cause overshoot.
5. Close the monitor to inspect the board, reply to requests or merge a task. Reopen it from the project menu or **Ctrl+K**. **Copy report** includes task results, blockers and recent test and delivery messages. Review it before sharing.

| Mode | Automatic starts | Delivery |
| --- | --- | --- |
| Supervised | One at a time, waiting at reviews or blocked cards | Manual review even if auto-commit is enabled |
| Assisted | One at a time, continuing after acceptance | Existing project rules can commit or merge eligible changes |
| Autonomous | Independent cards can share available workers in isolated worktrees | Same delivery rules and approval requirements |

**Pause** holds new starts. **Stop** also requests cancellation. A task waiting for an answer can still require intervention. The last selection is saved per project. After a restart, retry interrupted cards and use **Run selected** to resume pending work with a fresh budget. **Start scheduler** on the main toolbar returns to global scheduling, which can run unrelated cards. An active project review hold still applies across the project.

![Scoped task selection on the sample board](../assets/run-plan.png)

## Test an API or MCP tool

In **Run**, start the ASP.NET Core service. Open **HTTP & MCP** in the prototype workspace. Only local HTTP and HTTPS addresses are accepted. Responses are limited to 1 MiB and the client does not follow redirects.

- To discover routes, select **OpenAPI** and enter the document URL, such as `http://localhost:5077/openapi/v1.json`. Copy the desired route into the URL field, choose a verb and edit the JSON body.
- For the currency lab, use **MCP list** at `http://localhost:5077/mcp`. Select **MCP call**, enter `get_rate` and supply `{"from":"USD","to":"GBP"}`. Choose **Send** and confirm the call. Inspect the returned source and publication date.
- **Save by name** stores the URL, operation, tool and body in the local workspace, including backups. Keep secrets out of these fields. The optional bearer token is used for one request or MCP exchange and cleared from the editor.
- **Fix with Codex** opens a feedback draft. Redact sensitive details before sending. In **Run**, use **Next exception** to highlight the next matching log line.
- Capture a page or paste a screenshot in **Feedback**, choose **Set baseline**, then capture the updated view and choose **Compare**. The two original images appear side by side. Switching checkout or closing the window clears the baseline.

![A sample MCP request in the inspector](../assets/inspector.png)

## Recover an earlier version

Enable **Keep a Git checkpoint** under **Project settings → Git delivery and checkpoints**. Each attempt saves a local ref to committed HEAD under `refs/selkie/checkpoints/`. Uncommitted edits, ignored files, databases and external services are outside the checkpoint. Git refs belong to your repository and are separate from Selkie workspace backups.

In **Git checkpoints**, select two points or enter full commit IDs. Choose **Compare** to inspect the patch. The picker shows up to 1,000 refs. Pause scheduling, finish reviews, stop services and start with a clean checkout before switching branches.

- **Restore** and **Experiment** each open a new local branch at the selected revision. Return to your original branch with Git when ready.
- To undo one change, select the accepted isolated card on the board. Enter its merged tip as **From** and choose **Revert task**. Selkie requires one commit directly above the recorded base and no cards depending on it. It reverts that commit on a new branch. Resolve any conflict there or run `git revert --abort`. The original card stays accepted.

## Understand a repository

Press **Ctrl+Shift+A**. **Ask project** reads a bounded sample of tracked .NET files locally, skipping links and oversized inputs. It does not evaluate project files. Use **Dependencies** for project references and EF Core set declarations. Route names, sets and large files are clues for review. The scan does not resolve runtime routing, inspect a live database or prove a dependency graph is complete.

Enter a question and rescan to rank likely affected C# symbols. **Ask architect** and **Draft architecture guide** open editable read-only discussions. Review the content before sending it to Codex. Select an excerpt and use **Review in memory** to append it to the architecture draft. Only **Save** makes it persistent.

## Prepare a release

1. Pause scheduling, finish reviews and commit local changes. Open **Project tools → Release management**. Preview the next version and inspect first-parent changes. The increment suggestion uses conventional commit subjects. Choose a different increment and preview again if needed.
2. **Verify** runs the .NET build, tests and configured extra checks on your machine, then rechecks HEAD and the checkout. **Create branch** creates a local `release/vX.Y.Z` branch at the reviewed revision. It leaves the current checkout in place.
3. **Create local tag** creates a non-replacing annotated tag after confirmation. No project version files are rewritten. For an existing annotation use **Use existing tag at HEAD**.
4. In **Run → Delivery**, enter the version and choose **Prepare package profile…** with the default .NET profile. Pick a trusted project in the checkout, inspect the PowerShell command and choose **Run**. You can save the profile for reuse. Return to **Delivery**, review the output files and notes, then package the ZIP and SHA-256 checksums.
5. Remote actions are optional. **Push branch + tag** confirms the GitHub destination and sends the reviewed branch and annotation atomically. **GitHub draft** checks that the remote tag matches and uses GitHub CLI to prepare a draft. Review the notes, attach the desired artifacts and publish on GitHub. Packaging alone never uploads files.
