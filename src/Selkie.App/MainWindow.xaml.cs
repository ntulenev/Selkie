using System.Windows;
using System.Windows.Threading;
using Selkie.Presentation;

namespace Selkie.App;

/// <summary>
/// Owns the board refresh timer for the lifetime of the WPF window.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// Attaches the live workspace to its screen.
    /// </summary>
    /// <param name="screen">
    /// Board commands and observable state.
    /// </param>
    public MainWindow(IBoardScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        InitializeComponent();
        DataContext = screen;
        _timer.Tick += (_, _) => screen.RefreshIfChanged();
        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    private static readonly TimeSpan _refreshInterval = TimeSpan.FromMilliseconds(350);
    private readonly DispatcherTimer _timer = new() { Interval = _refreshInterval };
}
