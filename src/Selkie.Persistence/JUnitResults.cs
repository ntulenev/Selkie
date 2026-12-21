using System.Xml;
using Selkie.Abstractions;

namespace Selkie.Persistence;

/// <summary>
/// Counts fresh JUnit cases in Maven and Gradle reports without following checkout links.
/// </summary>
internal static class JUnitResults
{
    internal static bool Report(string folder, string preset, DateTime since, Action<string, string> log)
    {
        var reports = preset == "Maven" ? "target/surefire-reports" : "build/test-results/test";
        foreach (var part in reports.Split('/'))
        {
            folder = Path.Combine(folder, part);
            if (!Directory.Exists(folder)) return false;
            if (File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
                throw new TurnFailedException("JUnit report directory is linked.");
        }
        var passed = 0;
        var skipped = 0;
        var remaining = ReportBudget;
        var settings = new XmlReaderSettings { MaxCharactersInDocument = ReportBudget };
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("TEST-*.xml"))
        {
            if (file.LastWriteTimeUtc < since) continue;
            if (file.LinkTarget != null || file.Length > remaining)
                throw new TurnFailedException("JUnit report is linked or too large.");
            remaining -= file.Length;
            using var stream = file.OpenRead();
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "testcase") continue;
                using var item = reader.ReadSubtree();
                var skip = false;
                while (item.Read())
                {
                    if (item.NodeType != XmlNodeType.Element) continue;
                    if (item.LocalName is "error" or "failure")
                        throw new TurnFailedException($"Failed JUnit case in {file.Name}.");
                    if (item.LocalName == "skipped") skip = true;
                }
                if (skip) skipped++;
                else passed++;
            }
        }
        log("Tests", $"JUnit · Passed {passed} · Skipped {skipped}");
        return passed > 0;
    }

    private const long ReportBudget = 64 * 1024 * 1024;
}
