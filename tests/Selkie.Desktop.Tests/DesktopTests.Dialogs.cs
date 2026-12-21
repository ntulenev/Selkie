using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Selkie.App.Views;
using Selkie.Models.Board;
using Selkie.Presentation;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    private static void CheckWindowCaption(Window window)
    {
        const int windowsMajor = 10;
        const int windows11Build = 22000;
        if (!OperatingSystem.IsWindowsVersionAtLeast(windowsMajor, 0, windows11Build) || SystemParameters.HighContrast)
            return;

        // Caption and text colors are set-only attributes. Check both native return codes.
        Assert.True(WindowCaption.Apply(window));
    }

    private static void CheckColors(Window owner)
    {
        var primary = new Button { Style = (Style)owner.FindResource("Primary") };
        primary.ApplyTemplate();
        Contrast(primary.Foreground, primary.Background);
        Contrast(ColorOf("ErrorText"), ColorOf("EditorSurface"));
        foreach (var background in new[] { "CardSurface", "SelectedCard" })
        {
            Contrast(ColorOf("PriorityHigh"), ColorOf(background));
            Contrast(ColorOf("PriorityUrgent"), ColorOf(background));
        }

        Brush ColorOf(string key) => (Brush)owner.FindResource(key);
        static void Contrast(Brush text, Brush surface)
        {
            var ink = Brightness(((SolidColorBrush)text).Color);
            var paper = Brightness(((SolidColorBrush)surface).Color);
            var ratio = (Math.Max(ink, paper) + 0.05) / (Math.Min(ink, paper) + 0.05);
            Assert.True(ratio >= 4.5, $"{text} on {surface} measured {ratio:F2}");
        }

        static double Brightness(Color c) => 0.2126 * c.ScR + 0.7152 * c.ScG + 0.0722 * c.ScB;
    }

    private static void CheckPrompts(Window owner, TaskAccess access)
    {
        var item = new WorkItem(access.Item.ProjectId, "Реализовать механику случайного выбора места для чесания");
        var grant = new TaskAccess(item, access.Policy);
        var revoke = new TaskAccess(item.WithFullAccess(true), access.Policy);
        var cancel = new PromptDriver(prompt =>
        {
            Assert.Same(owner, prompt.Owner);
            Assert.Equal(WindowStyle.None, prompt.WindowStyle);
            Assert.False(WindowCaption.Apply(prompt));
            Assert.Equal("Task access", prompt.Title);
            Assert.Contains(item.Title, prompt.Message.Text);
            Assert.Contains("without approval", prompt.Details.Text);
            Assert.Equal("Grant full access", prompt.Accept.Content);
            Assert.True(prompt.Decline.IsDefault && prompt.Decline.IsCancel);
            Assert.Same(prompt.Decline, FocusManager.GetFocusedElement(prompt));
            Assert.False(prompt.Accept.IsDefault);
            Assert.Same(owner.FindResource("EditorSurface"), prompt.Surface.Background);
            Render(prompt, "task-access");
            SendKey(prompt, Key.Y);
            Assert.True(prompt.IsVisible);
            Click(prompt, "Cancel");
        });
        Assert.Equal(MessageBoxResult.No, cancel.Confirm(owner, grant.Confirmation, "Task access",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, grant.ActionLabel));

        var themes = Application.Current.Resources.MergedDictionaries;
        var dark = themes[0];
        CheckColors(owner);
        try
        {
            themes[0] = new ResourceDictionary
            {
                Source = new Uri("/Selkie.App;component/Themes/Light.xaml", UriKind.Relative)
            };
            CheckColors(owner);
            var confirm = new PromptDriver(prompt =>
            {
                Assert.Same(themes[0]["EditorSurface"], prompt.Surface.Background);
                Assert.Same(themes[0]["Accent"], prompt.Accept.Background);
                Render(prompt, "task-access-light");
                Click(prompt, "Revoke full access");
            });
            Assert.Equal(MessageBoxResult.Yes, confirm.Confirm(owner, revoke.Confirmation, "Task access",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, revoke.ActionLabel));
        }
        finally { themes[0] = dark; }

        var verbose = new PromptDriver(prompt =>
        {
            Assert.True(prompt.Body.ScrollableHeight > 0);
            Assert.True(prompt.ActualHeight <= prompt.MaxHeight);
            Assert.True(prompt.Decline.TranslatePoint(new Point(0, prompt.Decline.ActualHeight), prompt).Y
                <= prompt.ActualHeight);
            Assert.Equal("No", prompt.Decline.Content);
            Assert.Equal("Yes", prompt.Accept.Content);
            SendKey(prompt, Key.PageDown);
            Pump(() => prompt.Body.VerticalOffset > 0);
            SendKey(prompt, Key.Escape);
        });
        var lines = string.Join("\r\n", Enumerable.Repeat("dotnet test --no-build", 100));
        Assert.Equal(MessageBoxResult.No, verbose.Confirm(owner, "Run commands?\r\n\r\n" + lines,
            "Launch prototype", MessageBoxButton.YesNo, MessageBoxImage.Question));
        var close = new PromptDriver(prompt => prompt.Close());
        Assert.Equal(MessageBoxResult.No, close.Confirm(owner, "Delete?", buttons: MessageBoxButton.YesNo));
        var yes = new PromptDriver(prompt => SendKey(prompt, Key.Y));
        Assert.Equal(MessageBoxResult.Yes, yes.Confirm(owner, "Continue?", buttons: MessageBoxButton.YesNo));
        var notice = new PromptDriver(prompt =>
        {
            Assert.Equal("Selkie", prompt.Title);
            Assert.True(prompt.Accept.IsDefault);
            Assert.False(prompt.Decline.IsVisible);
            Assert.Equal("File_unavailable & busy\n\nRetry later.", prompt.Message.Text);
            Click(prompt, "OK");
        });
        Assert.Equal(MessageBoxResult.OK, notice.Confirm(null, "File_unavailable & busy\n\nRetry later."));
    }

    private static void SendKey(Window prompt, Key key) =>
        prompt.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(prompt),
            0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
}
