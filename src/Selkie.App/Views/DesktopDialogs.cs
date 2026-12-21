using System.Windows;
using Microsoft.Win32;

namespace Selkie.App.Views;

/// <summary>
/// Keeps native pickers and confirmation prompts replaceable per window without changing global UI state.
/// </summary>
internal class DesktopDialogs
{
    internal virtual void Open(Window window) => window.ShowDialog();

    internal virtual bool Pick(Window owner, CommonDialog dialog) => dialog.ShowDialog(owner) == true;

    internal virtual MessageBoxResult Confirm(Window owner, string message, string title = "",
        MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult fallback = MessageBoxResult.None) =>
        MessageBox.Show(owner, message, title, buttons, image, fallback);
}
