using System.IO;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed class StarterTests
{
    [Fact]
    public void NeverOverwritesExistingContent()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var kit in StarterFiles.Defaults())
            {
                StarterFiles.Create(root.FullName, kit.Label, kit);
                var file = Path.Combine(root.FullName, kit.Label, kit.FileName);
                Assert.Contains(kit.Content, File.ReadAllText(file));
                Assert.Throws<IOException>(() => StarterFiles.Create(root.FullName, kit.Label, kit));
                Assert.Throws<ArgumentException>(() => StarterFiles.Create(root.FullName, "..", kit));
            }
        }
        finally { root.Delete(true); }
    }
}
