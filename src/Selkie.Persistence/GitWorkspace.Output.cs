using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Checks whether a build directory is ignored and free of tracked files.
/// </summary>
public sealed partial class GitWorkspace
{
    /// <summary>
    /// Confirms that Git ignores the entire output directory in the expected checkout.
    /// </summary>
    /// <param name="checkout">
    /// Registered checkout.
    /// </param>
    /// <param name="relative">
    /// Relative path to an output directory.
    /// </param>
    /// <param name="token">
    /// Cancels Git queries.
    /// </param>
    public static async Task<bool> IgnoredOutputAsync(RepositoryPath checkout, string relative, CancellationToken token)
    {
        if (Path.IsPathRooted(relative) || relative.Split('/', '\\').Any(s => s is "" or "." or ".." or ".git") ||
            Path.GetFileName(relative) is not ("bin" or "obj")) return false;
        async Task<(int ExitCode, string Output, string Error)> Check(params string[] args) =>
            await Run("git", checkout.Value, token, args, cleanGitEnvironment: true);
        var root = await Check("rev-parse", "--show-toplevel");
        if (root.ExitCode != 0 || !Path.GetFullPath(root.Output.TrimEnd()).Equals(
            Path.GetFullPath(checkout.Value), StringComparison.OrdinalIgnoreCase)) return false;
        var path = relative.Replace('\\', '/') + "/";
        if ((await Check("check-ignore", "-q", "--", path)).ExitCode != 0) return false;
        var tracked = await Check("--literal-pathspecs", "ls-files", "-z", "--cached", "--others",
            "--exclude-standard", "--", path);
        return tracked.ExitCode == 0 && tracked.Output.Length == 0;
    }
}
