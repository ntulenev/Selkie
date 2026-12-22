using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Selkie.App.Views;

/// <summary>
/// Opens only reviewed local files in an explicitly selected desktop editor.
/// </summary>
internal static class ExternalEditor
{
    internal static string Choose(System.Windows.Window owner, DesktopDialogs dialogs)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose Zed, Rider, Visual Studio or VS Code",
            Filter = "Editors|zed.exe;rider64.exe;rider.exe;devenv.exe;Code.exe;Code - Insiders.exe"
        };
        if (!dialogs.Pick(owner, dialog)) return "";
        Validate(dialog.FileName);
        return dialog.FileName;
    }

    internal static void Open(string executable, string checkout, string path)
    {
        Validate(executable);
        var file = LocalReference.ResolveFile(checkout, path);
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = false
        };
        start.ArgumentList.Add(file);
        Process.Start(start)?.Dispose();
    }

    internal static void Validate(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.StartsWith(@"\\", StringComparison.Ordinal) ||
            !_editors.Contains(Path.GetFileName(executable)) || !File.Exists(executable))
            throw new InvalidOperationException("Choose Zed, Rider, Visual Studio or VS Code on this computer.");
    }

    private static readonly HashSet<string> _editors = new(StringComparer.OrdinalIgnoreCase)
        { "zed.exe", "rider64.exe", "rider.exe", "devenv.exe", "Code.exe", "Code - Insiders.exe" };
}
