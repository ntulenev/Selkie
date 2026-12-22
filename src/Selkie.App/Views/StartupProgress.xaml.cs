using System.Windows;

namespace Selkie.App.Views;

/// <summary>
/// Shows a temporary status only when loading or restoring a workspace takes noticeable time.
/// </summary>
public partial class StartupProgress : Window
{
    private StartupProgress(string message)
    {
        InitializeComponent();
        Message.Text = message;
    }

    internal static async Task WaitAsync(Task operation, string description)
    {
        if (await Task.WhenAny(operation, Task.Delay(Delay)) == operation || operation.IsCompleted)
        {
            await operation;
            return;
        }
        var notice = new StartupProgress(description);
        notice.Show();
        try { await operation; }
        finally { if (notice.IsVisible) notice.Close(); }
    }

    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(500);
}
