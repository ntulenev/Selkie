using System.Windows;
using Microsoft.Win32;
using Selkie.App.Views;

namespace Selkie.Desktop.Tests;

internal sealed class TestDialogs : DesktopDialogs
{
    internal override void Open(Window window)
    {
        LastView = window.GetType();
        window.Close();
    }

    internal override void OpenExternal(string target)
    {
        if (FailOpen) throw new System.ComponentModel.Win32Exception("Unable to open");
        ExternalTarget = target;
    }

    internal string? ExternalTarget { get; set; }
    internal bool FailOpen { get; set; }
    internal Type? LastView { get; private set; }

    internal override bool Pick(Window owner, CommonDialog dialog)
    {
        if (Path == null) return false;
        if (dialog is FileDialog file) file.FileName = Path;
        else if (dialog is OpenFolderDialog folder) folder.FolderName = Path;
        else throw new InvalidOperationException();
        return true;
    }

    internal override MessageBoxResult Confirm(Window? owner, string message, string title,
        MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult fallback, string? action)
    {
        LastPrompt = message;
        LastAction = action;
        return Answer;
    }

    internal string? Path { get; set; }
    internal string? LastAction { get; private set; }
    internal string LastPrompt { get; private set; } = "";
    internal MessageBoxResult Answer { get; set; } = MessageBoxResult.No;
}
