using System.IO;
using Selkie.Models.Projects;
using Selkie.Presentation;

namespace Selkie.App.Views;

/// <summary>
/// Creates a single-file prototype in a fresh child directory without running generated code.
/// </summary>
internal static class StarterFiles
{
    internal static PrototypeKit[] Defaults() =>
    [
        new()
        {
            Label = "ASP.NET Core API", FileName = "Api.cs", Stack = ".NET 10 · ASP.NET Core",
            Command = "dotnet run --file Api.cs",
            Architecture = "Keep endpoints thin. Put use cases in services and isolate external data sources.",
            Conventions = "Validate input and pass cancellation tokens through asynchronous calls.",
            Content = """
                #:sdk Microsoft.NET.Sdk.Web
                var app = WebApplication.CreateBuilder(args).Build();
                app.MapGet("/", () => "Ready");
                app.Run();
                """
        },
        new()
        {
            Label = "Console utility", FileName = "Tool.cs", Stack = ".NET 10 · C#",
            Command = "dotnet run --file Tool.cs",
            Architecture = "Keep the CLI adapter separate from domain rules.",
            Conventions = "Write results to stdout and errors to stderr.",
            Content = "Console.WriteLine(\"Ready\");"
        },
        new()
        {
            Label = "Java console", FileName = "Main.java", Stack = "Java",
            Command = "java Main.java",
            Architecture = "Keep the entry point small and extract domain logic into testable functions.",
            Conventions = "Follow the existing project style and add tests for behavior.",
            Content = """
                class Main { public static void main(String[] args) { System.out.println("Ready"); } }
                """
        },
        new()
        {
            Label = "Node HTTP server", FileName = "server.mjs", Stack = "Node.js",
            Command = "node server.mjs",
            Architecture = "Keep the entry point small and extract domain logic into testable functions.",
            Conventions = "Follow the existing project style and add tests for behavior.",
            Content = """
                import { createServer } from "node:http";
                createServer((_, res) => res.end("Ready")).listen(3000, "127.0.0.1");
                """
        },
        new()
        {
            Label = "Python utility", FileName = "main.py", Stack = "Python",
            Command = "python main.py",
            Architecture = "Keep the entry point small and extract domain logic into testable functions.",
            Conventions = "Follow the existing project style and add tests for behavior.",
            Content = """
                if __name__ == "__main__":
                    print("Ready")
                """
        },
        new()
        {
            Label = "Rust console", FileName = "main.rs", Stack = "Rust",
            Command = "rustc main.rs; if ($?) { .\\main.exe }",
            Architecture = "Keep the entry point small and extract domain logic into testable functions.",
            Conventions = "Follow the existing project style and add tests for behavior.",
            Content = """
                fn main() { println!("Ready"); }
                """
        },
        new()
        {
            Label = "Go console", FileName = "main.go", Stack = "Go",
            Command = "go run main.go",
            Architecture = "Keep the entry point small and extract domain logic into testable functions.",
            Conventions = "Follow the existing project style and add tests for behavior.",
            Content = """
                package main
                import "fmt"
                func main() { fmt.Println("Ready") }
                """
        },
        new()
        {
            Label = "Static web app", FileName = "index.html", Stack = "HTML · CSS · JavaScript",
            Command = "python -m http.server 8000 --bind 127.0.0.1",
            Architecture = "Use semantic HTML and small ES modules.",
            Conventions = "Support keyboard input and responsive layouts.",
            Content = """
                <!doctype html>
                <html lang="en">
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Prototype</title>
                <style>body{background:#101827;color:#54dbe5;font:1rem system-ui;margin:10vw}</style>
                <main><h1>Ready</h1><p>Your first prototype is running.</p></main>
                </html>
                """
        }
    ];

    internal static void Create(string root, string folder, PrototypeKit kit)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        var target = RepositoryPath.NewChild(root, folder).Value;
        var file = RepositoryPath.NewChild(target, kit.FileName).Value;
        if (string.IsNullOrWhiteSpace(kit.Content)) throw new ArgumentException("Enter starter code.");
        var temp = Path.Combine(root, ".starter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var staged = Path.Combine(temp, Path.GetFileName(file));
        try
        {
            using (var stream = new FileStream(staged, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(stream)) writer.WriteLine(kit.Content);
            Directory.Move(temp, target);
        }
        catch
        {
            File.Delete(staged);
            Directory.Delete(temp);
            throw;
        }
    }
}
