using System.Windows;
using Microsoft.Win32;

namespace Selkie.App.Views;

/// <summary>
/// Keeps native pickers and confirmation prompts replaceable per window without changing global UI state.
/// </summary>
internal class DesktopDialogs
{
    internal virtual void Open(Window window) => window.ShowDialog();

    internal virtual void OpenExternal(string target) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target)
            { UseShellExecute = true })?.Dispose();

    internal virtual bool Pick(Window owner, CommonDialog dialog) => dialog.ShowDialog(owner) == true;

    internal static void Notify(string message, string title, Window? owner = null,
        MessageBoxImage image = MessageBoxImage.Warning) =>
        new DesktopDialogs().Confirm(owner, message, title, image: image);

    internal virtual MessageBoxResult Confirm(Window? owner, string message, string title = "",
        MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None,
        MessageBoxResult fallback = MessageBoxResult.None, string? action = null)
    {
        owner ??= Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive)
            ?? Application.Current.MainWindow;
        var prompt = new PromptWindow(owner, message, title, buttons, image, fallback, action);
        Open(prompt);
        if (buttons == MessageBoxButton.OK) return MessageBoxResult.OK;
        return prompt.DialogResult == true ? MessageBoxResult.Yes : MessageBoxResult.No;
    }
}
