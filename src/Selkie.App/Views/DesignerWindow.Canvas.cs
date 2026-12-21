using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Selkie.Models.Workflows;

namespace Selkie.App.Views;

/// <summary>
/// Renders graph connections and translates canvas gestures into draft edits.
/// </summary>
public partial class DesignerWindow
{
    private void Paint()
    {
        Surface.Children.Clear();
        var nodes = _draft.Nodes.ToDictionary(n => n.Id);
        var width = nodes.Values.Select(n => n.X).DefaultIfEmpty().Max() + TILE_WIDTH + GAP + GAP;
        var height = nodes.Values.Select(n => n.Y).DefaultIfEmpty().Max() + TILE_HEIGHT + GAP;
        Surface.Width = Math.Max(width, Viewport.ViewportWidth / Scale.ScaleX);
        Surface.Height = Math.Max(height, Viewport.ViewportHeight / Scale.ScaleY);
        foreach (var link in _draft.Links)
            DrawLink(nodes[link.From], nodes[link.To], link.Failure);
        foreach (var node in nodes.Values)
        {
            var tile = new GraphTile(node, !_live && node.Id == _selected, _states.GetValueOrDefault(node.Id));
            if (IsBranch(node)) tile.Failure.Visibility = Visibility.Hidden;
            Canvas.SetLeft(tile, node.X);
            Canvas.SetTop(tile, node.Y);
            Surface.Children.Add(tile);
        }
    }

    private bool IsBranch(GraphNode node) => _draft.Links.Any(l => l.To == node.Id &&
        _draft.Nodes.Any(n => n.Id == l.From && n.Kind == NodeKind.Parallel));

    private void DrawLink(GraphNode from, GraphNode to, bool failure)
    {
        var brush = (Brush)FindResource(failure ? "RequestText" : "Accent");
        var line = new Polyline { Stroke = brush, StrokeThickness = LINE, IsHitTestVisible = false };
        if (failure) line.StrokeDashArray = new DoubleCollection { DASH, DASH };
        var start = Outlet(from, failure);
        var end = new Point(to.X, to.Y + MID_Y);
        line.Points.Add(start);
        if (failure)
        {
            var side = Math.Max(from.X, to.X) + TILE_WIDTH + GAP;
            line.Points.Add(new Point(start.X, start.Y + GAP));
            line.Points.Add(new Point(side, start.Y + GAP));
            line.Points.Add(new Point(side, to.Y - HALF_GAP));
            line.Points.Add(new Point(end.X - HALF_GAP, to.Y - HALF_GAP));
        }
        else if (start.X >= end.X || Math.Abs(start.Y - end.Y) > TILE_HEIGHT)
        {
            var y = from.Y + (start.Y < end.Y ? TILE_HEIGHT + GAP : -GAP);
            line.Points.Add(new Point(start.X + HALF_GAP, start.Y));
            line.Points.Add(new Point(start.X + HALF_GAP, y));
            line.Points.Add(new Point(end.X - HALF_GAP, y));
        }
        line.Points.Add(new Point(end.X - HALF_GAP, end.Y));
        line.Points.Add(end);
        Surface.Children.Add(line);
        Surface.Children.Add(new Polygon
        {
            Fill = brush, IsHitTestVisible = false,
            Points = new PointCollection
            {
                end, new(end.X - ARROW, end.Y - WING), new(end.X - ARROW, end.Y + WING)
            }
        });
    }

    private static Point Outlet(GraphNode node, bool failure) => failure
        ? new Point(node.X + MID_X, node.Y + TILE_HEIGHT) : new Point(node.X + TILE_WIDTH, node.Y + MID_Y);

    private void AddTool(NodeKind kind)
    {
        var button = new Button
        {
            Content = $"+   {kind}", HorizontalContentAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, TOOL_GAP), Cursor = Cursors.Hand
        };
        Point initial = default;
        button.PreviewMouseLeftButtonDown += (_, e) => initial = e.GetPosition(button);
        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && button.IsMouseCaptured &&
                (e.GetPosition(button) - initial).Length > SystemParameters.MinimumHorizontalDragDistance)
            {
                button.ReleaseMouseCapture();
                DragDrop.DoDragDrop(button, new DataObject(NODE_FORMAT, kind.ToString()), DragDropEffects.Copy);
            }
        };
        button.Click += (_, _) => AddNode(kind, new Point((Viewport.HorizontalOffset + GAP) / Scale.ScaleX,
            (Viewport.VerticalOffset + GAP) / Scale.ScaleY));
        Palette.Children.Add(button);
    }

    private void DropNode(object sender, DragEventArgs e)
    {
        if (!_live && e.Data.GetData(NODE_FORMAT) is string name && Enum.TryParse<NodeKind>(name, out var kind)
            && Enum.IsDefined(kind)) AddNode(kind, e.GetPosition(Surface));
    }

    private void AddNode(NodeKind kind, Point location) => Try(() =>
    {
        ApplyNode();
        var position = location;
        while (_draft.Nodes.Any(n => Math.Abs(n.X - position.X) < GAP && Math.Abs(n.Y - position.Y) < GAP))
            position.Offset(GAP, GAP);
        var node = _draft.Add(kind, Clamp(position.X), Clamp(position.Y));
        SelectNode(node);
        Status.Text = "Drag the node to move it. Drag from an output port to a target node.";
    });

    private static int Clamp(double value) => (int)Math.Clamp(Math.Round(value), 0, GraphNode.MAX_POSITION);

    private GraphNode? Hit(Point point) => _draft.Nodes.LastOrDefault(n =>
        new Rect(n.X, n.Y, TILE_WIDTH, TILE_HEIGHT).Contains(point));

    private void Press(object sender, MouseButtonEventArgs e)
    {
        if (_live) return;
        BeginGesture(e.GetPosition(Surface));
        if (_moving != null || _port != null) Surface.CaptureMouse();
        e.Handled = true;
    }

    internal void BeginGesture(Point point)
    {
        Try(() =>
        {
            ApplyNode();
            var node = Hit(point);
            if (_port != null)
            {
                Connect(node);
                return;
            }
            SelectNode(node);
            if (node == null) return;
            var failure = GraphNode.CanFail(node.Kind) && !IsBranch(node) &&
                (Outlet(node, true) - point).Length <= PORT;
            if (failure || node.Kind != NodeKind.Finish && (Outlet(node, false) - point).Length <= PORT)
            {
                var start = Outlet(node, failure);
                _port = new GraphLink(node.Id, 0, failure);
                _preview = new Line
                {
                    X1 = start.X, Y1 = start.Y, X2 = point.X, Y2 = point.Y,
                    Stroke = (Brush)FindResource(failure ? "RequestText" : "Accent"), StrokeThickness = LINE
                };
                Surface.Children.Add(_preview);
                Status.Text = "Choose a destination. Esc cancels this connection.";
            }
            else
            {
                _moving = node.Id;
                _offset = point - new Point(node.X, node.Y);
            }
        });
    }

    private void Move(object sender, MouseEventArgs e) =>
        UpdateGesture(e.GetPosition(Surface), e.LeftButton == MouseButtonState.Pressed);

    internal void UpdateGesture(Point point, bool pressed)
    {
        if (_preview != null)
        {
            _preview.X2 = point.X;
            _preview.Y2 = point.Y;
        }
        if (_moving == null || !pressed) return;
        var index = _draft.Nodes.FindIndex(n => n.Id == _moving);
        _draft.Nodes[index] = _draft.Nodes[index] with
            { X = Clamp(point.X - _offset.X), Y = Clamp(point.Y - _offset.Y) };
        Paint();
    }

    private void Release(object sender, MouseButtonEventArgs e)
    {
        Surface.ReleaseMouseCapture();
        EndGesture(e.GetPosition(Surface));
    }

    internal void EndGesture(Point point)
    {
        _moving = null;
        if (_port == null) return;
        var target = Hit(point);
        if (target?.Id != _port.From) Try(() => Connect(target));
    }

    private void Connect(GraphNode? node)
    {
        var link = _port!;
        CancelConnection();
        if (node == null) return;
        _draft.Connect(link with { To = node.Id });
        SelectNode(Current);
        Status.Text = "Connected. Select the source to remove a connection.";
    }

    private void CancelConnection()
    {
        _port = null;
        _preview = null;
        Paint();
        Status.Text = "Connection cancelled.";
    }

    private void Fit(object sender, RoutedEventArgs e) => FitCanvas();
    private void ZoomIn(object sender, RoutedEventArgs e) => Zoom(Scale.ScaleX + ZOOM_STEP);
    private void ZoomOut(object sender, RoutedEventArgs e) => Zoom(Scale.ScaleX - ZOOM_STEP);

    private void FitCanvas()
    {
        var width = _draft.Nodes.Select(n => n.X).DefaultIfEmpty().Max() + TILE_WIDTH + GAP + GAP;
        var height = _draft.Nodes.Select(n => n.Y).DefaultIfEmpty().Max() + TILE_HEIGHT + GAP;
        Zoom(Math.Min(1, Math.Min(Viewport.ActualWidth / width, Viewport.ActualHeight / height)));
        Viewport.ScrollToHome();
    }

    private void Zoom(double value)
    {
        Scale.ScaleX = Scale.ScaleY = Math.Clamp(value, MIN_ZOOM, MAX_ZOOM);
        ZoomLabel.Content = $"{Scale.ScaleX:P0}";
        Paint();
    }

    private const string NODE_FORMAT = "Selkie.Node";
    private const double MIN_ZOOM = 0.25, MAX_ZOOM = 2, ZOOM_STEP = 0.1;
    private const int TILE_WIDTH = 204, TILE_HEIGHT = 98, MID_X = 102, MID_Y = 49;
    private const int GAP = 28, HALF_GAP = 14, LINE = 2, ARROW = 10, WING = 5, DASH = 4, PORT = 16, TOOL_GAP = 6;
    private GraphLink? _port;
    private Line? _preview;
    private int? _moving;
    private Vector _offset;
}
