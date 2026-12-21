using System.Text.RegularExpressions;

namespace Selkie.App.Hosting;

/// <summary>
/// Converts common runtime failures to short, repeatable diagnostics without sending raw service output.
/// </summary>
internal static class RuntimeEvidence
{
    internal static string Describe(string output)
    {
        var problem = _patterns.FirstOrDefault(p => output.Contains(p.Key, StringComparison.OrdinalIgnoreCase));
        if (problem.Key == null) return "";
        var locations = _locations.Matches(output).Select(m => m.Value).Distinct().Take(LocationLimit);
        return (problem.Value + " " + string.Join(", ", locations)).Trim();
    }

    private const int LocationLimit = 5;
    private static readonly Regex _locations = new(
        @"[\w.-]{1,100}\.(?:cs|js|ts|java|py|rs|go)(?::(?:line )?\d+|""?, line \d+)",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
    private static readonly Dictionary<string, string> _patterns = new()
    {
        ["migration failed"] = "Database migration failed.",
        ["FlywayException"] = "Database migration failed.",
        ["Unhandled exception"] = "Unhandled service exception.",
        ["Traceback (most recent call last)"] = "Python traceback.",
        ["Exception in thread"] = "Unhandled JVM exception.",
        ["uncaughtException"] = "Uncaught JavaScript exception.",
        ["UnhandledPromiseRejection"] = "Unhandled promise rejection.",
        ["panic: "] = "Service panic.",
        ["panicked at"] = "Service panic.",
        ["HTTP/1.1 500"] = "HTTP 500 response.",
        ["address already in use"] = "Service port is busy."
    };
}
