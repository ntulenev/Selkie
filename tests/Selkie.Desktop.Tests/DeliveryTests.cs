using System.IO;
using System.IO.Compression;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class DeliveryTests
{
    [Fact]
    public void PackageRequiresReviewIfContentsChanged()
    {
        var root = Directory.CreateTempSubdirectory("selkie-audit-output-");
        try
        {
            var output = root.CreateSubdirectory("dist");
            var file = Path.Combine(output.FullName, "index.html");
            File.WriteAllText(file, "reviewed");
            var reviewed = LocalDelivery.Manifest(root.FullName, "dist");
            File.WriteAllText(file, "replaced");
            var error = Assert.Throws<IOException>(() =>
                LocalDelivery.Package(root.FullName, "dist", root.FullName, "1.0.0", "readme", reviewed, default));
            Assert.Contains("changed", error.Message);
            Assert.Single(root.GetDirectories());
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void ExportsOnlyReviewedFilesAndRefusesOverwrites()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var source = root.CreateSubdirectory("dist");
            File.WriteAllText(Path.Combine(source.FullName, "index.html"), "Welcome");
            var list = LocalDelivery.Manifest(root.FullName, "dist");
            string Export() => LocalDelivery.Package(root.FullName, "dist", root.FullName,
                "1.2.3", "Use a browser", list, default);
            var folder = Export();
            using (var zip = ZipFile.OpenRead(Path.Combine(folder, "prototype-1.2.3.zip")))
                Assert.Equal("index.html", Assert.Single(zip.Entries).FullName);
            Assert.Equal(2, File.ReadAllLines(Path.Combine(folder, "SHA256SUMS.txt")).Length);
            Assert.Throws<IOException>(() => Export());
            File.WriteAllText(Path.Combine(source.FullName, ".env"), "hidden");
            Assert.Throws<IOException>(() => LocalDelivery.Manifest(root.FullName, "dist"));
        }
        finally { root.Delete(true); }
    }
}
