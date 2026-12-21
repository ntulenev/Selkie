using System.Text;
using Selkie.Abstractions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Streams history output independently of the size limits used for task review.
/// </summary>
public sealed partial class GitWorkspace
{
    /// <inheritdoc/>
    public async Task<GitStatus> StatusAsync(RepositoryPath path, CancellationToken token)
    {
        string? checkout = null;
        var pending = new List<string>();
        var more = false;
        await ReadFieldsAsync(path, ["status", "--porcelain=v1", "--no-renames", "--branch", "-z"], field =>
        {
            if (checkout == null) checkout = field.TrimStart('#', ' ');
            else if (pending.Count < STATUS_LIMIT) pending.Add(field);
            else more = true;
            return !more;
        }, token);
        return new GitStatus { Checkout = checkout ?? "", Pending = [.. pending], More = more };
    }

    internal static async Task<IEnumerable<LanguageProfile>> AffectedAsync(Project project, CancellationToken token)
    {
        var plan = project.Policy.Languages;
        if (!plan.AffectedOnly || plan.Additional.IsEmpty || project.Policy.AutoCommit) return plan.Components();
        const int prefix = 3;
        var paths = new List<string>();
        var unknown = false;
        await ReadFieldsAsync(project.Path, ["status", "--porcelain=v1", "--no-renames", "-uall", "-z"], field =>
        {
            unknown = field.Length <= prefix || paths.Count >= STATUS_LIMIT;
            if (!unknown) paths.Add(field[prefix..]);
            return !unknown;
        }, token);
        return unknown ? plan.Components() : plan.Affected(paths);
    }

    private static async Task ReadFieldsAsync(RepositoryPath path, string[] arguments, Func<string, bool> consume,
        CancellationToken token, char separator = '\0')
    {
        var field = new StringBuilder();
        await StreamGitAsync(path, arguments, block =>
        {
            var rest = block.Span;
            int end;
            while ((end = rest.IndexOf(separator)) >= 0)
            {
                field.Append(rest[..end]);
                var next = consume(field.ToString());
                field.Clear();
                if (!next) return false;
                rest = rest[(end + 1)..];
            }
            field.Append(rest);
            return true;
        }, token);
        if (field.Length > 0) consume(field.ToString());
    }

    private static async Task StreamGitAsync(RepositoryPath path, string[] arguments,
        Func<ReadOnlyMemory<char>, bool> consume, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(_timeout);
        using var process = StartProcess("git", path.Value, HistoryArguments(arguments), true);
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            var buffer = new char[BUFFER_SIZE];
            int length;
            while ((length = await process.StandardOutput.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (!consume(buffer.AsMemory(0, length))) return;
            }
            await process.WaitForExitAsync(timeout.Token);
            if (process.ExitCode != 0) throw new IOException((await errors).Trim());
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Git took too long. Narrow the search and retry.");
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            await errors;
        }
    }

    private static string[] HistoryArguments(string[] arguments) =>
        ["--no-pager", "--no-optional-locks", "--literal-pathspecs", "-c", "core.fsmonitor=false", .. arguments];

    private const int STATUS_LIMIT = 500;
}
