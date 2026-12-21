using System.Windows;
using Selkie.App.Views;
using Xunit;

namespace Selkie.Desktop.Tests;

internal sealed class PromptDriver(Action<PromptWindow> interact) : DesktopDialogs
{
    internal override void Open(Window window)
    {
        var prompt = Assert.IsType<PromptWindow>(window);
        prompt.WindowStartupLocation = WindowStartupLocation.Manual;
        prompt.Left = prompt.Top = -30000;
        Exception? failure = null;
        prompt.ContentRendered += (_, _) =>
        {
            try
            {
                interact(prompt);
                Assert.False(prompt.IsVisible);
            }
            catch (Exception error) { failure = error; }
            finally { if (prompt.IsVisible) prompt.Close(); }
        };
        base.Open(prompt);
        Assert.Null(failure);
    }
}
