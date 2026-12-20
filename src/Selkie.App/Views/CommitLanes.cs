using System.Windows;
using System.Windows.Media;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Draws connected first-parent lines, branch junctions and merge nodes across virtualized rows.
/// </summary>
public sealed class CommitLanes : FrameworkElement
{
    /// <summary>
    /// Repaints reused list elements when their commit changes.
    /// </summary>
    public CommitLanes() => DataContextChanged += (_, _) => InvalidateVisual();

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (DataContext is not CommitRow row) return;
        var center = ActualHeight * HALF;
        var node = new Point(X(row.Lane), center);
        foreach (var lane in row.Through)
            drawingContext.DrawLine(Stroke(lane), new Point(X(lane), 0), new Point(X(lane), ActualHeight));
        if (row.Incoming) drawingContext.DrawLine(Stroke(row.Lane), new Point(node.X, 0), node);
        foreach (var next in row.Outgoing)
        {
            var end = new Point(X(next), ActualHeight);
            var curve = new StreamGeometry();
            using (var shape = curve.Open())
            {
                shape.BeginFigure(node, false, false);
                shape.BezierTo(new Point(node.X, ActualHeight), new Point(end.X, center), end, true, false);
            }
            drawingContext.DrawGeometry(null, Stroke(next), curve);
        }
        var color = Stroke(row.Lane);
        drawingContext.DrawEllipse(row.Merge ? Brushes.MidnightBlue : color.Brush, color, node, RADIUS, RADIUS);
        if (row.Merge) drawingContext.DrawEllipse(color.Brush, null, node, DOT, DOT);
    }

    private double X(int lane)
    {
        var spacing = ProjectHistory.SPACING * Math.Min(1, (ActualWidth - PADDING) / (Width - PADDING));
        return PADDING + spacing * lane;
    }

    private static Pen Stroke(int index) => _pens[index % _pens.Length];

    private static Pen Frozen(Brush color)
    {
        var pen = new Pen(color, STROKE);
        pen.Freeze();
        return pen;
    }

    private const int PADDING = 19;
    private const double STROKE = 2;
    private const double HALF = 0.5;
    private const double RADIUS = 5;
    private const double DOT = 2;
    private static readonly Pen[] _pens =
    [
        Frozen(Brushes.MediumTurquoise), Frozen(Brushes.CornflowerBlue), Frozen(Brushes.SandyBrown),
        Frozen(Brushes.Plum), Frozen(Brushes.MediumSeaGreen), Frozen(Brushes.HotPink)
    ];
}
