# Changelog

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
