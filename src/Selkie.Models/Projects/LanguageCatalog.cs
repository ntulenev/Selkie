using System.Collections.Immutable;

namespace Selkie.Models.Projects;

/// <summary>
/// Provides the ordered list of language defaults used when creating or editing a project.
/// </summary>
public static class LanguageCatalog
{
    public static ImmutableArray<LanguageProfile> Presets { get; } =
    [
        new(),
        new()
        {
            Language = "Java", Preset = "Maven",
            Restore = "mvn.cmd dependency:go-offline", Build = "mvn.cmd compile",
            Test = "mvn.cmd test", Run = "mvn.cmd spring-boot:run",
            Package = "mvn.cmd package"
        },
        new()
        {
            Language = "Java", Preset = "Gradle",
            Restore = "gradle.bat dependencies", Build = "gradle.bat classes",
            Test = "gradle.bat test --rerun-tasks", Run = "gradle.bat bootRun",
            Package = "gradle.bat assemble"
        },
        new()
        {
            Language = "Node.js", Preset = "npm",
            Restore = "npm.cmd install", Build = "npm.cmd run build",
            Test = "npm.cmd test", Run = "npm.cmd run dev",
            Package = "npm.cmd pack"
        },
        new()
        {
            Language = "Node.js", Preset = "pnpm",
            Restore = "pnpm.cmd install", Build = "pnpm.cmd run build",
            Test = "pnpm.cmd test", Run = "pnpm.cmd run dev",
            Package = "pnpm.cmd pack"
        },
        new()
        {
            Language = "Python", Preset = "pytest",
            Restore = "python -m pip install -r requirements.txt", Build = "python -m compileall -q -x '[\\\\/](venv|.venv|node_modules)[\\\\/]' .",
            Test = "python -m pytest -q", Run = "python main.py",
            Package = "python -m build"
        },
        new()
        {
            Language = "Python", Preset = "uv",
            Restore = "uv sync", Build = "uv run python -m compileall -q -x '[\\\\/](venv|.venv|node_modules)[\\\\/]' .",
            Test = "uv run python -m pytest -q", Run = "uv run main.py",
            Package = "uv run python -m build"
        },
        new()
        {
            Language = "Python", Preset = "FastAPI",
            Restore = "python -m pip install -r requirements.txt", Build = "python -m compileall -q -x '[\\\\/](venv|.venv|node_modules)[\\\\/]' .",
            Test = "python -m pytest -q", Run = "python -m uvicorn main:app",
            Package = "python -m build"
        },
        new()
        {
            Language = "Python", Preset = "Django",
            Restore = "python -m pip install -r requirements.txt", Build = "python -m compileall -q -x '[\\\\/](venv|.venv|node_modules)[\\\\/]' .",
            Test = "python manage.py test", Run = "python manage.py runserver",
            Package = "python -m build"
        },
        new()
        {
            Language = "Rust", Preset = "Cargo",
            Restore = "cargo fetch", Build = "cargo build",
            Test = "cargo test", Run = "cargo run",
            Package = "cargo package --no-verify"
        },
        new()
        {
            Language = "Go", Preset = "Go modules",
            Restore = "go mod download", Build = "go build ./...",
            Test = "go test -count=1 -v ./...", Run = "go run .",
            Package = "go build -o app.exe ."
        },
        new()
        {
            Language = "Custom", Preset = "PowerShell", Restore = "", Build = "", Test = "", Run = "", Package = ""
        }
    ];
}
