using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Selkie.App.Views;
using Selkie.Models.Workflows;
using Selkie.Presentation.ViewModels;
using Xunit;

namespace Selkie.Desktop.Tests;

public sealed partial class DesktopTests
{
    private static void CheckWorkspaceFiles(DataWindow window, TestDialogs prompts, string root)
    {
        Click(window, "Create backup");
        prompts.Path = Path.Combine(root, "manual.zip");
        Click(window, "Create backup");
        Pump(() => window.Panel.IsEnabled && window.Status.Text.StartsWith("Saved "));
        Assert.True(File.Exists(prompts.Path));
        Click(window, "Create backup");
        Assert.Contains("existing archive", window.Status.Text);
        Click(window, "Restore on next launch");
        Pump(() => window.Panel.IsEnabled && window.Status.Text.StartsWith("No change"), () => window.Status.Text);
        Assert.False(window.CancelRestore.IsEnabled);
        prompts.Answer = MessageBoxResult.Yes;
        Click(window, "Restore on next launch");
        Pump(() => window.Panel.IsEnabled && window.CancelRestore.IsEnabled);
        Click(window, "Cancel restore");
        Pump(() => window.Panel.IsEnabled);
        Assert.False(window.CancelRestore.IsEnabled);
        prompts.Path = Path.Combine(root, "support.zip");
        Click(window, "Export diagnostics");
        Pump(() => window.Panel.IsEnabled);
        Assert.True(File.Exists(prompts.Path), window.Status.Text);
        Click(window, "Apply retention");
        Pump(() => window.Status.Text == "Retention saved.");
        Descendants(window).OfType<System.Windows.Controls.Expander>().Single().IsExpanded = true;
        window.UpdateLayout();
        var original = window.Budget.Text;
        window.Budget.Text = "oops";
        Click(window, "Apply limits");
        Assert.DoesNotContain("Limits saved", window.Status.Text);
        window.Budget.Text = original;
        Click(window, "Apply limits");
        Pump(() => window.Status.Text.StartsWith("Limits saved"), () => window.Status.Text);
        prompts.Answer = MessageBoxResult.No;
        prompts.Path = null;
    }

    private static void CheckDesigner(DesignerWindow window, TestDialogs prompts, string root)
    {
        CheckMarkdown();
        CheckCanvas(window);
        Click(window, "+");
        Click(window, "−");
        Click(window, "Export");
        prompts.Path = Path.Combine(root, "workflow.yaml");
        Click(window, "Export");
        Pump(() => window.IsEnabled);
        Assert.True(File.Exists(prompts.Path), window.Status.Text);
        Click(window, "Copy");
        Assert.EndsWith(" copy", window.FlowName.Text);
        Click(window, "Import");
        Assert.EndsWith(" copy", window.FlowName.Text);
        prompts.Answer = MessageBoxResult.Yes;
        Click(window, "Import");
        Pump(() => window.IsEnabled);
        Assert.StartsWith("Imported", window.Status.Text);
        Click(window, "Copy");
        Click(window, "Save");
        Pump(() => window.IsEnabled);
        Assert.StartsWith("Saved", window.Status.Text);
        Click(window, "Delete");
        Pump(() => window.IsEnabled);
        Assert.StartsWith("Template removed", window.Status.Text);
        File.WriteAllText(prompts.Path, "{");
        Click(window, "Import");
        Pump(() => window.IsEnabled);
        Assert.DoesNotContain("Imported draft", window.Status.Text);
        prompts.Path = null;
    }

    private static void CheckGraphLinks(GraphDesigner draft)
    {
        var start = draft.Nodes.Single(n => n.Kind == NodeKind.Start);
        var end = draft.Nodes.Single(n => n.Kind == NodeKind.Finish);
        var implement = draft.Add(NodeKind.Implement, 10, 10);
        var branch = draft.Add(NodeKind.Parallel, 20, 20);
        var agent = draft.Add(NodeKind.Agent, 30, 30);
        var review = draft.Add(NodeKind.Check, 40, 40);
        Assert.NotNull(implement.Profile);
        Assert.Equal(ProfileAccess.ReadOnly, review.Profile?.Access);
        Assert.Throws<ArgumentException>(() => draft.Connect(new(end.Id, agent.Id)));
        Assert.Throws<ArgumentException>(() => draft.Connect(new(agent.Id, start.Id)));
        Assert.Throws<ArgumentException>(() => draft.Connect(new(agent.Id, end.Id, true)));
        Assert.Throws<ArgumentException>(() => draft.Connect(new(agent.Id, agent.Id)));
        draft.Connect(new(branch.Id, agent.Id));
        draft.Connect(new(branch.Id, agent.Id));
        draft.Connect(new(branch.Id, review.Id));
        Assert.Equal(2, draft.Links.Count(l => l.From == branch.Id));
        draft.Connect(new(review.Id, agent.Id, true));
        draft.Connect(new(review.Id, agent.Id));
        draft.Connect(new(review.Id, end.Id));
        Assert.Equal(end.Id, draft.Links.Single(l => l.From == review.Id && !l.Failure).To);
        Assert.Equal(agent.Id, draft.Links.Single(l => l.From == review.Id && l.Failure).To);
        draft.Remove(agent.Id);
        Assert.DoesNotContain(draft.Links, link => link.To == agent.Id);
        Assert.Equal(agent.Id, draft.Add(NodeKind.Test, 10, 10).Id);
        while (draft.Nodes.Count < WorkflowGraph.MAX_NODES) draft.Add(NodeKind.Build, 10, 10);
        Assert.Throws<ArgumentException>(() => draft.Add(NodeKind.Build, 10, 10));
    }

    private static void CheckMarkdown()
    {
        var rich = new MarkdownText
        {
            SourceText = """
                # Change
                > *Note* **important** `var x`
                > [guide](docs/readme.md) [site](https://example.invalid) [local](#ref)

                [unsupported](javascript:alert) [credentials](https://user@example.invalid)
                ![image](https://example.invalid/picture.png)

                | Code | Rate |
                | ---- | ---- |
                | EUR | **1** |

                1. First
                2. Second

                - Another
                - Item

                ```mermaid
                graph TD
                Load --> Save --> Review
                ```

                ```cs
                public static bool Run() => true;
                ```
                """
        };
        var blocks = rich.Document.Blocks.Cast<Block>().ToArray();
        Assert.Equal(2, blocks.OfType<System.Windows.Documents.List>().Count());
        var diagram = Assert.Single(blocks.OfType<BlockUIContainer>().Select(b => b.Child).OfType<WrapPanel>());
        Assert.Equal(3, diagram.Children.OfType<Border>().Count());
        Assert.Equal(2, blocks.OfType<BlockUIContainer>().Count(b => b.Child is Button));
        var links = blocks.OfType<Paragraph>().SelectMany(p => p.Inlines.Cast<Inline>()).OfType<Hyperlink>();
        Assert.Collection(links,
            file => Assert.Equal("docs/readme.md", file.ToolTip),
            web => Assert.Equal("https://example.invalid", web.ToolTip));
        var table = Assert.Single(blocks.OfType<Table>());
        Assert.Equal(2, table.RowGroups[0].Rows.Count);
        Assert.Equal(2, table.RowGroups[0].Rows[1].Cells.Count);
        Assert.Equal(FontWeights.SemiBold, table.RowGroups[0].Rows[0].FontWeight);
        Assert.True(((Paragraph)blocks[0]).FontSize > rich.FontSize);
        var large = new string('x', 150_000);
        rich.SourceText = large;
        Assert.Equal(large, ((Run)((Paragraph)rich.Document.Blocks.FirstBlock!).Inlines.FirstInline!).Text);
    }

    private static void CheckCanvas(DesignerWindow window)
    {
        GraphTile Tile(string name) => window.Surface.Children.OfType<GraphTile>().First(t => t.Kind.Text == name);
        static Point Origin(GraphTile tile) => new(Canvas.GetLeft(tile), Canvas.GetTop(tile));
        var start = Origin(Tile("START"));
        var finish = Origin(Tile("FINISH"));
        window.BeginGesture(start + new Vector(20, 20));
        window.UpdateGesture(start + new Vector(80, 90), false);
        Assert.Equal(start, Origin(Tile("START")));
        window.UpdateGesture(start + new Vector(40, 35), true);
        window.EndGesture(start + new Vector(40, 35));
        Assert.Equal(start + new Vector(20, 15), Origin(Tile("START")));
        window.BeginGesture(start + new Vector(40, 35));
        window.UpdateGesture(start + new Vector(20, 20), true);
        window.EndGesture(start + new Vector(20, 20));
        var port = start + new Vector(203, 49);
        window.BeginGesture(port);
        window.UpdateGesture(finish, true);
        Assert.Contains("destination", window.Status.Text);
        window.EndGesture(new Point(-1, -1));
        window.BeginGesture(new Point(-10, -10));
        var add = window.Palette.Children.OfType<Button>().Single(b => b.Content.ToString()!.EndsWith("Approval"));
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.UpdateLayout();
        Assert.Contains("Drag the node", window.Status.Text);
        Click(window, "Remove node");
        Click(window, "Validate");
        Assert.StartsWith("Valid workflow", window.Status.Text);
    }

    private static void CheckProfiles(LanguageWindow window, TestDialogs prompts, string root)
    {
        prompts.Path = Path.Combine(root, "profiles.json");
        Click(window, "Export…");
        Pump(() => window.IsEnabled);
        Assert.True(File.Exists(prompts.Path), window.Notice.Text);
        Click(window, "↑");
        Click(window, "Add");
        Assert.Equal(3, window.Components.Items.Count);
        prompts.Answer = MessageBoxResult.No;
        Click(window, "Import…");
        Pump(() => window.IsEnabled);
        Assert.Equal(3, window.Components.Items.Count);
        Click(window, "Remove");
        prompts.Answer = MessageBoxResult.Yes;
        Click(window, "Import…");
        Pump(() => window.IsEnabled);
        Assert.StartsWith("Review all", window.Notice.Text);
        Assert.Equal(2, window.Components.Items.Count);
        prompts.Path = null;
        prompts.Answer = MessageBoxResult.No;
    }

    private static void CheckSql(DatabaseWindow window, TestDialogs prompts, string root)
    {
        void Run(string label)
        {
            Click(window, label);
            Pump(() => window.Body.IsEnabled);
        }
        Run("Restore…");
        Assert.Contains("Capture", window.Status.Text);
        Run("Relationships");
        window.Tables.SelectedIndex = 0;
        Run("Snapshot table");
        Assert.StartsWith("Captured", window.Status.Text);
        Run("Draft sample rows");
        Assert.Contains("demo_orders", window.Sql.Text);
        prompts.Path = Path.Combine(root, "migration.sql");
        File.WriteAllText(prompts.Path, "DELETE FROM orders");
        Run("Load migration…");
        Assert.Equal("DELETE FROM orders", window.Sql.Text);
        prompts.Answer = MessageBoxResult.No;
        Run("Run SQL…");
        Assert.Contains("Run all SQL", prompts.LastPrompt);
        prompts.Answer = MessageBoxResult.Yes;
        Run("Run SQL…");
        Run("Browse rows");
        Assert.Empty(window.Result.Items.Cast<object>());
        Run("Restore…");
        Assert.StartsWith("Restored", window.Status.Text);
        Run("Browse rows");
        Assert.Equal(4, window.Result.Items.Count);
        prompts.Path = null;
        prompts.Answer = MessageBoxResult.No;
    }

    private static void CheckSource(SourceWindow window, TestDialogs prompts)
    {
        window.Line.Text = "9999";
        Click(window, "Go");
        Assert.Contains("Choose line", window.Status.Text);
        var original = window.Editor.Text;
        window.Editor.AppendText("unsaved");
        Click(window, "Reload");
        Assert.EndsWith("unsaved", window.Editor.Text);
        prompts.Answer = MessageBoxResult.Yes;
        Click(window, "Reload");
        Pump(() => window.IsEnabled);
        Assert.Equal(original, window.Editor.Text);
        prompts.Answer = MessageBoxResult.No;
    }

    private static void CheckDelivery(StudioWindow window, TestDialogs prompts, string root)
    {
        var destination = Directory.CreateTempSubdirectory("selkie-export-");
        try
        {
            Click(window, "Generate notes");
            Assert.Contains("Northwind", window.Notes.Text);
            prompts.Answer = MessageBoxResult.Yes;
            Click(window, "Generate notes");
            Assert.Contains("## Recent work", window.Notes.Text);
            prompts.Path = destination.FullName;
            window.ReleaseVersion.Text = "1.2.3";
            Click(window, "Create local release…");
            Pump(() => window.PackButton.IsEnabled);
            Assert.StartsWith("Created ZIP", window.Notice.Text);
            Assert.Single(destination.GetFiles("*.zip", SearchOption.AllDirectories));
            prompts.Path = Path.Combine(root, "Demo.csproj");
            File.WriteAllText(prompts.Path, "<Project />");
            window.ReleaseVersion.Text = "bad";
            Click(window, "Prepare package profile…");
            Assert.Contains("X.Y.Z", window.Notice.Text);
            window.ReleaseVersion.Text = "1.2.3";
            Click(window, "Prepare package profile…");
            Assert.Contains("publish command", window.Notice.Text);
            window.DeliveryTab.IsSelected = true;
            window.UpdateLayout();
            prompts.Path = null;
            prompts.Answer = MessageBoxResult.No;
        }
        finally { destination.Delete(true); }
    }
}
