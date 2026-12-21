using System.IO;
using System.Windows;
using Selkie.App.Views;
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
        Pump(() => window.Status.Text.StartsWith("Limits saved"));
        prompts.Answer = MessageBoxResult.No;
        prompts.Path = null;
    }

    private static void CheckDesigner(DesignerWindow window, TestDialogs prompts, string root)
    {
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
