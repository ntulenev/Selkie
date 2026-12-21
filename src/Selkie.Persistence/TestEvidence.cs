using System.Text.RegularExpressions;
using Selkie.Models.Projects;

namespace Selkie.Persistence;

/// <summary>
/// Accepts positive counts from supported runners. An exit code alone never proves test discovery.
/// </summary>
internal static class TestEvidence
{
    internal static bool Report(LanguageProfile profile, string output, Action<string, string> log)
    {
        var pattern = profile.Language switch
        {
            "Node.js" => @"^(?:[#ℹ] pass |Tests:\s+(?:\d+ \w+, )*|[ \t]*Tests\s+)(\d+)(?: passed|\s*$)",
            _ => @"^SELKIE_TESTS_PASSED=(\d+)\r?$"
        };
        var count = Regex.Matches(output, pattern, RegexOptions.Multiline, _timeout)
            .Sum(m => long.TryParse(m.Groups[1].Value, out var value) ? value : 0L);
        log("Tests", count > 0 ? $"Passed {count}" : "No executed tests recognized.");
        return count > 0;
    }

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(1);
}
