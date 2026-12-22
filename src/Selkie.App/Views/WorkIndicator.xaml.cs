using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Selkie.App.Views;

/// <summary>
/// Shows delayed, motion-aware feedback scoped to one pending operation.
/// </summary>
public partial class WorkIndicator : UserControl
{
    /// <summary>
    /// Creates a dormant indicator that releases its timer whenever its host is hidden.
    /// </summary>
    public WorkIndicator()
    {
        InitializeComponent();
        Ring.RenderTransform = new RotateTransform();
        Segment.RenderTransform = new TranslateTransform();
        _timer.Tick += Tick;
        IsVisibleChanged += (_, _) => Reset();
        Loaded += (_, _) => Reset();
        Unloaded += (_, _) => Stop();
    }

    private void Reset()
    {
        Stop();
        if (!Busy || !IsVisible || !IsLoaded) return;
        _elapsed.Restart();
        _timer.Interval = Delay;
        _timer.Start();
    }

    private void Stop()
    {
        _timer.Stop();
        _elapsed.Reset();
        Display.Visibility = Elapsed.Visibility = Visibility.Collapsed;
        Animate(false);
    }

    private void Tick(object? sender, EventArgs args)
    {
        if (!Busy || !IsVisible || !IsLoaded) { Stop(); return; }
        Display.Visibility = Visibility.Visible;
        _timer.Interval = TickPeriod;
        var motion = SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        if (_moving != motion) Animate(motion);
        if (!ShowElapsed || _elapsed.Elapsed < ShowTimeAfter) return;
        Elapsed.Text = _elapsed.Elapsed.ToString(@"hh\:mm\:ss");
        Elapsed.Visibility = Visibility.Visible;
    }

    private void Animate(bool enabled)
    {
        _moving = enabled;
        Ring.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, null);
        Segment.RenderTransform.BeginAnimation(TranslateTransform.XProperty, null);
        var line = BackgroundWork && enabled;
        Ring.Visibility = line ? Visibility.Collapsed : Visibility.Visible;
        Track.Visibility = line ? Visibility.Visible : Visibility.Collapsed;
        if (!enabled) return;
        var motion = new DoubleAnimation(0, line ? Track.Width - Segment.Width : FullTurn, Cycle)
        {
            AutoReverse = line,
            RepeatBehavior = RepeatBehavior.Forever
        };
        if (line) Segment.RenderTransform.BeginAnimation(TranslateTransform.XProperty, motion);
        else Ring.RenderTransform.BeginAnimation(RotateTransform.AngleProperty, motion);
    }

    public bool Busy
    {
        get => (bool)GetValue(BusyProperty);
        set => SetValue(BusyProperty, value);
    }

    public bool BackgroundWork { get; set; }
    public bool ShowElapsed { get; set; } = true;

    public static readonly DependencyProperty BusyProperty = DependencyProperty.Register(
        nameof(Busy), typeof(bool), typeof(WorkIndicator),
        new PropertyMetadata(false, (sender, _) => ((WorkIndicator)sender).Reset()));

    private const double FullTurn = 360;
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan Cycle = TimeSpan.FromMilliseconds(900);
    private static readonly TimeSpan TickPeriod = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShowTimeAfter = TimeSpan.FromSeconds(5);
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly Stopwatch _elapsed = new();
    private bool _moving;
}
