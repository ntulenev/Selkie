using System.Reflection;
using Selkie.Abstractions;
namespace Selkie.Desktop.Tests;

public class MergedWorkspace : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        method!.Name == "GitAsync" ? Task.FromResult(Review) : throw new NotSupportedException();
    public static GitReview Review { get; } = new("test", "branch", "main", "revision", "revision", "") { CanCleanup = true };
}
