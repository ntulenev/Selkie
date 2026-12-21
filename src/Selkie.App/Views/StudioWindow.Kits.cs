using System.Windows;
using System.Windows.Controls;
using Selkie.Presentation;

namespace Selkie.App.Views;

/// <summary>
/// Edits reusable starter templates and transfers guidance through Project memory review.
/// </summary>
public partial class StudioWindow
{
    private void ListKits(string? selected = null)
    {
        var items = _board.Workspace.Starters.Concat(StarterFiles.Defaults()).DistinctBy(k => k.Label).ToArray();
        Kits.ItemsSource = items;
        Kits.SelectedItem = items.FirstOrDefault(k => k.Label == selected) ?? items[0];
    }

    private PrototypeKit EditedKit() => new()
    {
        Label = KitName.Text.Trim(), FileName = KitFile.Text.Trim(), Stack = KitStack.Text,
        Architecture = KitArchitecture.Text, Conventions = KitRules.Text, Command = KitCommand.Text,
        Content = KitSource.Text
    };

    private void LoadKit(object sender, SelectionChangedEventArgs e)
    {
        if (Kits.SelectedItem is not PrototypeKit kit) return;
        KitName.Text = kit.Label;
        KitFile.Text = kit.FileName;
        KitStack.Text = kit.Stack;
        KitArchitecture.Text = kit.Architecture;
        KitRules.Text = kit.Conventions;
        KitCommand.Text = kit.Command;
        KitSource.Text = kit.Content;
    }

    private async void StoreKit(object sender, RoutedEventArgs e)
    {
        var kit = EditedKit();
        if (kit.Label.Length == 0) { Notice.Text = "Name the template first."; return; }
        _board.Workspace.Starters.RemoveAll(k => k.Label == kit.Label);
        _board.Workspace.Starters.Insert(0, kit);
        try { await _board.SaveLayoutAsync(); }
        catch (Exception error) { Notice.Text = error.GetBaseException().Message; return; }
        ListKits(kit.Label);
        Notice.Text = "Template saved for all local projects.";
    }

    private void DeleteKit(object sender, RoutedEventArgs e)
    {
        _board.Workspace.Starters.RemoveAll(k => k.Label == KitName.Text.Trim());
        _board.SaveLayout();
        ListKits();
    }

    private void UseGuidance(object sender, RoutedEventArgs e)
    {
        var editor = _board.EditMemory();
        editor.Stack = KitStack.Text;
        editor.Architecture = KitArchitecture.Text;
        editor.Guidelines = KitRules.Text;
        new MemoryWindow(this, editor).ShowDialog();
    }

    private void CreateStarter(object sender, RoutedEventArgs e)
    {
        try
        {
            var kit = EditedKit();
            var folder = KitFolder.Text.Trim();
            StarterFiles.Create(_root, folder, kit);
            var profile = new LaunchProfile
            {
                Name = folder, Folder = folder, Command = kit.Command,
                Url = kit.Command == StarterFiles.Defaults().Last().Command ? "http://127.0.0.1:8000/" : ""
            };
            _detected.Insert(0, profile);
            Populate(folder);
            Pages.SelectedIndex = 0;
            Notice.Text = $"Created {folder}. Review the command and save a profile to reuse it.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
}
