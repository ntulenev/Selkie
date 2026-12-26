# Working with language profiles

Selkie runs on Windows x64. Pick the language of the repository you are working on in **New project → Main language**. You can change it later under **Project settings**. Existing projects and new projects start with **.NET**. You only need the development tools for your own projects when using the packaged app.

For a new repository, [Set up project…](selkie-8.md) creates source files and tests and chooses a matching main profile. Choosing a language alone only configures commands. You can still add a second component later.

![Project editor](../assets/project.png)

## Try a Java API and a TypeScript frontend

Suppose your repository has a Spring Boot app in `api/` with `pom.xml` and `mvnw.cmd` and a React app in `web/` with `package.json` and `pnpm-lock.yaml`.

1. Choose the root Git folder. Select **Java → Configure…**. The scan reads filenames. It does not install packages or run scripts.
2. Select the `api` Maven suggestion and click **Use suggestion**. Check the folder and wrapper commands. The Run command for Spring Boot is `.\mvnw.cmd spring-boot:run`. For a plain Java application replace it with your own launch command.
3. Click **Add**. Choose the `web` pnpm suggestion and click **Use suggestion**. Set **Depends on** to `api` if your web app consumes the API contract. Use `pnpm.cmd run build`, `pnpm.cmd test` and `pnpm.cmd run dev` only if those scripts exist.
4. Choose **Restore before checks** if you need to install dependencies. Choose **Only affected components** to shorten local task checks. Click **Apply**. The project is still a draft.
5. Under **Before review**, enable **Build** and **Test** for this trusted checkout. Save. The architect and coding agent see languages, toolchains and component folders. Use the optional frameworks field for versions, libraries and conventions.
6. Create a card such as “Add a currency selector to the web app. Load available codes from the API and test the empty response.” Inspect **Verification** and **Tests** in the execution log before accepting it.
7. Press **F5**. Select the API or frontend run profile, check the working directory and command, then run it. Set the loopback URL to preview it. Save both profiles if you want to configure a service group. To prepare artifacts, choose a **Package** profile and review its command before running it.

![Component and command editor](../assets/profiles.png)

## Presets

| Main language | Tool choices | What to check first |
| --- | --- | --- |
| .NET | SDK | Default commands use the current component directory. Choose a directory with one solution or project. |
| Java | Maven, Gradle | Install a JDK and a build tool, or review the detected Windows wrapper. Gradle reruns tests for fresh reports. |
| Node.js | npm, pnpm | Covers JavaScript, TypeScript and React. Edit the script names to match your package. |
| Python | pytest, uv, FastAPI, Django | Check the Python environment, dependencies and entry point. The package command needs the Python build module. |
| Rust | Cargo | Build and test a crate. Review package settings before distributing it. |
| Go | Go modules | Tests use verbose output. Adjust the main package path for apps under `cmd/`. |
| Custom | Windows PowerShell | Supply commands for enabled checks. Leave unused actions empty. |

**Run → Templates** also has single-file starters. These give you an entry point and a launch command. Add a build manifest and test project separately when the build tool requires them.

## Which checks run

List prerequisites first, using **↑** to reorder. The first entry sets the main language. Each component needs a unique path such as `api`, `clients/web` or `.` for the checkout root. Separate dependencies with commas. Selecting another toolchain replaces that component’s command defaults.

During normal task checks, affected mode uses staged, unstaged and untracked paths in the current checkout. The deepest matching folder owns each change. Dependents and prerequisites run in list order. A root component always runs. No pending changes, an unknown path or a change list over 500 entries runs everything. Release checks and projects with automatic commits always run all components. Use full checks for shared code or changes already committed on a branch.

Commands run under your Windows account outside the sandbox, with input closed, a 15-minute limit per check and bounded output. Only use trusted checkouts, wrappers and profiles. Restore runs before enabled checks and may access the network. A failing command must return a nonzero exit code. For multi-step scripts, explicitly propagate each failure. Keep credentials out of commands, logs, backups and exports.

## Test evidence

With **Block verification when no executed tests are reported** selected, each checked component must report at least one successful test. A successful process exit by itself is insufficient.

- Default .NET tests use TRX. Edited .NET commands can emit the custom marker below.
- Maven and Gradle read fresh `TEST-*.xml` JUnit files directly under `target/surefire-reports` or `build/test-results/test`. For multi-module builds, configure individual module folders.
- Python supports pytest and unittest summaries. Cargo, verbose Go, Node TAP and common Jest or Vitest summaries use console output. Prefer plain output with color disabled. Unrecognized or truncated summaries can block strict checks.
- A trusted **Custom** runner can print a line like `SELKIE_TESTS_PASSED=3` from its actual results. Keep nonzero exit codes for failures.

## Source navigation

**Ask project** scans tracked files locally. The built-in survey uses C# syntax and lightweight declaration matching in other languages. It can miss declarations. For more detail, enter `tree-sitter` with a configured grammar or a stdio language server such as `jedi-language-server` in the optional symbols field. Save, open **Ask project → File symbols…**, select a file and review the prompt. This runs the tool on the host. Results are added to the editable report. The LSP client requests top-level document symbols for a single file with a 30-second timeout. Some servers require additional initialization or workspace support.

## Share a provider template

**Configure… → Export…** saves the active draft as JSON. **Import…** replaces the editor draft after confirmation. Review every component, click **Apply**, then **Save**. Imported plans keep the destination project’s check permissions. The format does not load plugin assemblies or enable permissions.

Use [the example template](custom-profile.json) as a starting point for a different build tool. For a custom test runner, add the evidence marker described above if you require strict verification. The version 1 contract has `Version` and `Plan`, with a `Main` profile, ordered `Additional` profiles, `RestoreFirst` and `AffectedOnly`. Use the `Custom` and `PowerShell` pair for tools outside the catalog. Each command is a single line of up to 1,000 characters. The reader rejects unknown fields, unsupported versions, forward references and duplicate component paths. The limit is 24 components and 1 MiB per file.

Developers extending the catalog can use `LanguageCatalog.Presets` and `ProfileTemplate.Export` / `Parse` from Selkie.Models. Run `dotnet test Selkie.slnx --filter FullyQualifiedName~LanguageProfileTests` to check compatibility. Set `SELKIE_PROFILE_SMOKE=1` only with the required local toolchains installed to run the optional real builds. Set `SELKIE_TREE_SITTER_TEST=1` to exercise a local Tree-sitter CLI with its Python grammar.

After a Release build, run `./build/Test-Profiles.ps1 -Profile Npm,Cargo` to check selected installed toolchains. The script requires a passing TRX result for each requested check and fails if a test was skipped or missing. Other options include `Pytest` (with Jedi), `Go`, `Maven`, `TreeSitter` and `Starters` (all generated projects). Real builds may download dependencies.
