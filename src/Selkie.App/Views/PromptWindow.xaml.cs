using System.Windows;
using System.Windows.Input;

namespace Selkie.App.Views;

/// <summary>
/// Shows a themed modal notice or question, keeping the decision buttons outside the scrollable message.
/// </summary>
internal partial class PromptWindow : Window
{
    internal PromptWindow(Window? owner, string message, string title, MessageBoxButton buttons,
        MessageBoxImage image, MessageBoxResult fallback, string? action)
    {
        InitializeComponent();
        Title = string.IsNullOrWhiteSpace(title) ? "Selkie" : title;
        if (owner is { IsVisible: true, WindowState: not WindowState.Minimized }) Owner = owner;
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
        }
        var area = WindowBounds.WorkingArea(Owner);
        Width = Math.Min(Width, area.Width);
        MaxHeight = Math.Min(MaxHeight, area.Height);

        _message = message;
        var question = buttons == MessageBoxButton.YesNo;
        _yesNoKeys = question && action == null;
        Symbol.Text = image == MessageBoxImage.Warning ? WARNING : question ? QUESTION : INFORMATION;
        if (image == MessageBoxImage.Warning) Symbol.SetResourceReference(ForegroundProperty, "RequestText");
        var parts = message.ReplaceLineEndings("\n").Split("\n\n", question ? 2 : 1);
        Message.Text = parts[0];
        if (parts.Length > 1)
        {
            Message.FontWeight = FontWeights.SemiBold;
            Details.Text = parts[1];
            Details.Visibility = Visibility.Visible;
        }
        Accept.Content = question ? action ?? "Yes" : "OK";
        Decline.Content = action == null ? "No" : "Cancel";
        Decline.Visibility = question ? Visibility.Visible : Visibility.Collapsed;
        Decline.IsDefault = question && fallback != MessageBoxResult.Yes;
        Accept.IsDefault = !Decline.IsDefault;
        FocusManager.SetFocusedElement(this, Decline.IsDefault ? Decline : Accept);
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Approve(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            try { Clipboard.SetText(Title + Environment.NewLine + _message); }
            catch (System.Runtime.InteropServices.COMException) { /* Another application owns the clipboard. */ }
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        switch (e.Key)
        {
            case Key.Escape:
            case Key.N when _yesNoKeys:
                Close();
                break;
            case Key.Y when _yesNoKeys && !e.IsRepeat:
                DialogResult = true;
                break;
            case Key.PageDown:
                Body.PageDown();
                break;
            case Key.PageUp:
                Body.PageUp();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private const string WARNING = "\uE7BA";
    private const string QUESTION = "\uE897";
    private const string INFORMATION = "\uE946";
    private readonly string _message;
    private readonly bool _yesNoKeys;
}
