# Git history scale tests

The WPF test opens the Git history window offscreen against two synthetic repositories. It uses local Git, a disposable board and the desktop test harness. It does not call Codex or fetch from a remote.

## Reproduce the run on Windows

Use PowerShell 7, Git, Python 3 and the .NET 10 SDK. Run from the repository root. Choose a new fixture directory with a short path. The generator writes 10,000 sample files and two Git object stores. The long filenames in the second repository stay in Git.

```powershell
$fixtures = Join-Path $PWD 'artifacts/history-example'
python build/history-fixtures.py $fixtures
if ($LASTEXITCODE) { throw 'Fixture creation failed' }
$env:SELKIE_HISTORY_FIXTURES = $fixtures
try {
    dotnet test tests/Selkie.Desktop.Tests -c Release --filter FullyQualifiedName~RendersBoardAndExercisesBoundActions
    if ($LASTEXITCODE) { throw 'WPF test failed' }
    Get-ChildItem $fixtures -Filter 'history-*.log' |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1 |
        Get-Content
} finally {
    Remove-Item Env:SELKIE_HISTORY_FIXTURES
}
```

For another run, reuse the existing directory and skip fixture creation. Each run creates a timing log in that folder. Wait for the test process to finish before reading it.

## What the tests cover

- The main fixture spans about 23 years with 100,000 commits and 1,000 merges. Open its newest commit, verify the first 250 paths out of 10,000 and jump to the last file. The test counts realized WPF rows independently of the size of the page.
- Switch to a 3.6 MB text patch, verify the truncation flag and check that a small patch resets it. Load four older pages, check for 1,000 distinct graph rows, and confirm the same selection and patch objects remain.
- Ask the reader directly for the final 200 commits. Search for the root through the window using a hash prefix, then search for message text beyond the loaded graph.
- The second fixture has 12,000 long paths. Its Git file list exceeds the previous two-million-character limit. Select the last directory group, filter by the final filename, then open its patch.
- The ordinary core tests cover literal text, author, UTC date and hash filters, rename pairs, an extremely long single line, limits on pending status and graph lanes across page boundaries.

## v4.4.0 release run

On the original v4.3.1 fixtures, the final Windows Release run produced these observations. Each duration measures one step, starting at the previous checkpoint.

| Step | Time | Result |
| --- | ---: | --- |
| Open graph, enumerate 10,000 files, preview first patch | 2.27 s | 200 commits, 250 paths, six file rows realized |
| Open last file from the last page | 0.64 s | Correct patch |
| Select 3.6 MB text patch | 0.77 s | 38,019 characters and an explicit truncation notice |
| Append four pages | 4.36 s | 1,000 distinct rows with original selection and patch |
| Read final page directly | 0.95 s | Root commit present |
| Find root by hash prefix | 1.72 s | One matching commit |
| Search messages beyond loaded pages | 2.23 s | Paged results |
| Open 12,000 long paths | 1.16 s | First patch loaded |
| Filter by directory and final path | 0.71 s | Correct last patch |

The longest dispatcher interval on that run was 379 ms while opening the first window. During graph paging the longest was 119 ms. An earlier development run under heavier load recorded a 2.77 s interval. These are individual samples and visible pauses are still possible.

## Version 10.0.0 scrolling checks

The desktop walkthrough sends wheel input through a constrained Git history list, the task editor and execution logs. It checks the reading position during output updates and returns to the first card after scrolling to the last card in a 5,000-task lane. The test also checks fractional wheel steps, direct movement with animations disabled, horizontal scrolling and handoff from an inner editor to an outer pane.

Set `SELKIE_SCREENSHOTS` to a private output directory before running the walkthrough to save the sample screens and `board-layout.txt`. The measurements cover a 342 × 560 window with 8, 500 and 5,000 cards. The test records the initial layout and 20 selection changes separately. It limits the number of realized buttons without setting a machine-specific time threshold.

The Windows release check with coverage enabled displayed six file rows for the first page of a 10,000-file commit. It retained the selected patch while paging to 1,000 commits, found the root of the 100,000-commit history and opened the last of 12,000 long paths. These are offscreen input and layout checks. Physical touchpads, display refresh rates and screen scaling can affect perceived smoothness.

## Interpreting the results

The timer records elapsed wall time and the longest interval between nominal 20 ms dispatcher ticks for each step. These observations include Git process startup, WPF rendering, hardware load and warm caches. The test gates correctness. It does not enforce a frame rate or load every graph row at once.

Older pages extend the existing graph. Memory still grows with the rows you load. Each changed-file page scans the commit's path stream to count all matches and directory groups, retaining one page of paths and the group counts. Hash prefix search walks reachable IDs. Network drives, many live branches or unusually large histories can still take time.
