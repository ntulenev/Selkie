using System.Windows;
using System.Windows.Controls;
using Selkie.App.ViewModels;

namespace Selkie.App;

/// <summary>
/// Desktop shell and presentation-only scrolling behavior.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// Attaches the live board to the desktop window.
    /// </summary>
    /// <param name="viewModel">
    /// Board presentation state and commands.
    /// </param>
    public MainWindow(BoardViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void FollowLog(object sender, TextChangedEventArgs e)
    {
        var box = (TextBox)sender;
        if (!box.IsKeyboardFocusWithin) box.ScrollToEnd();
    }
}
