using System.IO;
using System.Reflection;
using Selkie.Abstractions;
namespace Selkie.Desktop.Tests;

public class MergedWorkspace : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name == nameof(IGitWorkspace.IndexAsync)) return Task.FromResult(new[] { "Rates.csproj" });
        if (method!.Name == nameof(IGitWorkspace.RepositoryAsync))
        {
            RepositoryCalls++;
            return Task.FromResult(Checkout);
        }
        if (method.Name != nameof(IGitWorkspace.GitAsync)) throw new NotSupportedException();
        Expected = (GitReview?)args![3];
        return Fail ? Task.FromException<GitReview>(new IOException("Offline")) : Task.FromResult(Response);
    }

    internal string Checkout { get; set; } = "";
    internal int RepositoryCalls { get; private set; }
    internal bool Fail { get; set; }
    internal GitReview? Expected { get; private set; }
    internal GitReview Response { get; set; } = Review;
    public static GitReview Review { get; } = new("test", "branch", "main", "revision", "revision", "") { CanCleanup = true };
}
