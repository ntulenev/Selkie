using System.IO;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class ExplorerTests
{
    [Fact]
    public void ReadsTextButRejectsEscapesAndBinary()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "query.cs"), "var name = \"Привет\";");
            Assert.Contains("Привет", StudioWindow.ReadSource(root.FullName, "query.cs"));
            Assert.Throws<ArgumentException>(() => StudioWindow.ReadSource(root.FullName, "../secret"));
            File.WriteAllBytes(Path.Combine(root.FullName, "binary"), [0]);
            Assert.Throws<IOException>(() => StudioWindow.ReadSource(root.FullName, "binary"));
        }
        finally { root.Delete(true); }
    }
}
