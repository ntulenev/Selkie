using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Builds an empty repository in a sibling folder before publishing it at the requested path.
/// </summary>
public sealed partial class GitWorkspace
{
    /// <inheritdoc/>
    public Task InitializeAsync(RepositoryPath path, CancellationToken token, ProjectSetup? starter = null) =>
        InitializeAsync(path, token, starter, new StackVerifier());

    internal static async Task InitializeAsync(RepositoryPath path, CancellationToken token, ProjectSetup? starter,
        IVerifier verifier)
    {
        ArgumentNullException.ThrowIfNull(path);
        token.ThrowIfCancellationRequested();
        var parent = Path.GetDirectoryName(path.Value);
        if (parent == null || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("Choose an existing parent folder.");
        if (Path.Exists(path.Value))
            throw new IOException("This folder already exists. Choose a new name or open an existing repository.");
        var temp = Path.Combine(parent, $".selkie-init-{Guid.NewGuid():N}");
        if (Path.Exists(temp)) throw new IOException("Choose a different destination.");
        Directory.CreateDirectory(temp);
        try
        {
            await InitializeGit(temp, token, "init", "--initial-branch=main", "--template=");
            if (starter != null)
            {
                await ProjectScaffold.WriteAsync(temp, starter, token);
                await InitializeGit(temp, token, "-c", "core.hooksPath=.git/disabled-hooks", "add", "--", ".");
            }
            await InitializeGit(temp, token, "-c", "core.hooksPath=.git/disabled-hooks",
                "-c", "user.name=Selkie", "-c", "user.email=selkie@localhost",
                "commit", "--allow-empty", "--no-gpg-sign", "-m", "Initialize project");
            if (starter is { Verify: true })
            {
                var check = new Project("Starter", new RepositoryPath(temp))
                {
                    VerifyBuild = true, VerifyTests = true,
                    Policy = new ExecutionPolicy { RequireTests = true, Languages = new() { Main = starter.Profile() } }
                };
                var details = "";
                try { await verifier.VerifyAsync(check, (_, line) => details = line, token); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    const int maxDetails = 400;
                    throw new IOException($"Starter checks failed. {ex.Message} " +
                        details[Math.Max(0, details.Length - maxDetails)..], ex);
                }
            }
            token.ThrowIfCancellationRequested();
            Directory.Move(temp, path.Value);
        }
        catch
        {
            if (Directory.Exists(temp) && !File.GetAttributes(temp).HasFlag(FileAttributes.ReparsePoint))
            {
                var files = new EnumerationOptions
                {
                    RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint
                };
                foreach (var file in new DirectoryInfo(temp).EnumerateFiles("*", files)) file.IsReadOnly = false;
                Directory.Delete(temp, recursive: true);
            }
            throw;
        }
    }

    private static async Task InitializeGit(string directory, CancellationToken token, params string[] arguments)
    {
        var result = await Run("git", directory, token, arguments, cleanGitEnvironment: true);
        if (result.ExitCode != 0) throw new IOException($"Git initialization failed. {result.Error}");
    }
}
