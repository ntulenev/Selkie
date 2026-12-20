using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Selkie.Models.Workflows;

namespace Selkie.App.Views;

/// <summary>
/// A draggable operation with separate outcome ports and live execution state.
/// </summary>
public partial class GraphTile : UserControl
{
    internal GraphTile(GraphNode node, bool selected, string? status)
    {
        InitializeComponent();
        Tag = node.Id;
        Kind.Text = node.Kind.ToString().ToUpperInvariant();
        Number.Text = $"#{node.Id}";
        Title.Text = node.Label;
        Detail.Text = status ?? node.Profile?.Name ?? node.Kind switch
        {
            NodeKind.Start => "Task input", NodeKind.Finish => "Ready for review",
            NodeKind.Join => "Wait for all branches", NodeKind.Parallel => "Read-only branches",
            NodeKind.Approval => "Human decision", _ => "Project verification"
        };
        ToolTip = $"{node.Label}\n{node.Prompt}".Trim();
        var accent = status switch
        {
            "Running" => Brushes.Gold, "Passed" => Brushes.MediumAquamarine,
            "Failed" or "Retry" or "Stopped" => Brushes.Salmon,
            _ => (Brush)FindResource(node.Kind == NodeKind.Approval ? "RequestText" : "Accent")
        };
        Kind.Foreground = accent;
        if (selected || status != null) Frame.BorderBrush = accent;
        if (selected) Frame.Background = (Brush)FindResource("SelectedProject");
        if (node.Kind == NodeKind.Start) Input.Visibility = Visibility.Hidden;
        if (node.Kind == NodeKind.Finish) Success.Visibility = Visibility.Hidden;
        if (!GraphNode.CanFail(node.Kind)) Failure.Visibility = Visibility.Hidden;
    }
}
