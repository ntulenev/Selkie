using System.Windows;
using Microsoft.Win32;
using Selkie.Presentation;

namespace Selkie.App.Hosting;

/// <summary>
/// Native dialogs owned by the active desktop window.
/// </summary>
internal sealed class DesktopActions : IDesktopActions
{
    /// <inheritdoc/>
    public string? PickRepository()
    {
        var dialog = new OpenFolderDialog { Title = "Select repository root" };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> PickFiles()
    {
        var dialog = new OpenFileDialog
        {
            Multiselect = true, Title = "Attach images or UTF-8 files",
            Filter = "Images and documents|*.png;*.jpg;*.jpeg;*.webp;*.md;*.txt;*.json;*.csv;*.cs|All files|*.*"
        };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileNames : [];
    }

    /// <inheritdoc/>
    public bool ConfirmDeletion(string title) =>
        MessageBox.Show(Application.Current.MainWindow, $"Delete “{title}” and its history?", "Delete task",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <inheritdoc/>
    public void ReportError(string message) => MessageBox.Show(Application.Current.MainWindow, message, "Selkie");
}
