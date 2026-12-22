using Selkie.Models.Board;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Selkie.App.Hosting;
using Selkie.Models.Projects;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Edits an isolated toolchain draft. Applying returns it to the project form without starting any command.
/// </summary>
public partial class LanguageWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal LanguageWindow(Window owner, BoardEditor editor)
    {
        InitializeComponent();
        Owner = owner;
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        _root = editor.Creating ? "" : editor.Path;
        Result = editor.Languages;
        _items = Result.Components().ToList();
        RestoreFirst.IsChecked = Result.RestoreFirst;
        Affected.IsChecked = Result.AffectedOnly;
        Tool.ItemsSource = LanguageCatalog.Presets.Select(p => new { Label = $"{p.Language}  ·  {p.Preset}" });
        Refresh(0);
        Detect.IsEnabled = Path.IsPathFullyQualified(_root);
        if (Detect.IsEnabled) Loaded += Scan;
        else Notice.Text = "Choose a repository in the project editor to enable detection.";
    }

    private async void Scan(object sender, RoutedEventArgs e)
    {
        Detect.IsEnabled = false;
        Notice.Text = "Looking for project files…";
        try
        {
            _found = await Task.Run(() => Directory.Exists(_root)
                ? LanguageDetection.Detect(_root).Take(DetectionLimit).ToList() : []);
            Found.ItemsSource = _found.Select(p => new { Label = $"{p.Folder}   ·   {p.Language}   /   {p.Preset}" });
            Found.SelectedIndex = 0;
            Suggestions.Visibility = _found.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            Notice.Text = _found.Count == 0 ? "No project markers found. Choose a toolchain manually." :
                "Use a suggestion to replace the selected component. Review local wrappers before use.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
        finally { Detect.IsEnabled = true; }
    }

    private void UseSuggested(object sender, RoutedEventArgs e)
    {
        if (Found.SelectedIndex < 0) return;
        _items[_index] = _found[Found.SelectedIndex];
        Refresh(_index);
    }

    private void SelectComponent(object sender, SelectionChangedEventArgs e)
    {
        if (_binding || Components.SelectedIndex < 0) return;
        Save();
        Refresh(Components.SelectedIndex);
    }

    private void ChangeTool(object sender, SelectionChangedEventArgs e)
    {
        if (_binding || Tool.SelectedIndex < 0) return;
        _items[_index] = LanguageCatalog.Presets[Tool.SelectedIndex] with
            { Folder = Folder.Text.Trim(), DependsOn = Depends.Text.Trim() };
        Refresh(_index);
    }

    private void Refresh(int index)
    {
        _binding = true;
        _index = index;
        Components.ItemsSource = _items.Select((p, i) => new
            { Label = $"{(i == 0 ? "Main" : (i + 1).ToString())}   ·   {p.Language}    {p.Folder}" }).ToArray();
        Components.SelectedIndex = index;
        var item = _items[index];
        Tool.SelectedIndex = LanguageCatalog.Presets.Select(p => p.Preset).ToList().IndexOf(item.Preset);
        Folder.Text = item.Folder;
        Depends.Text = item.DependsOn;
        Restore.Text = item.Restore;
        BuildCheck.Text = item.Build;
        Test.Text = item.Test;
        RunApp.Text = item.Run;
        Package.Text = item.Package;
        Symbols.Text = item.Symbols;
        _binding = false;
    }

    private void Save() => _items[_index] = _items[_index] with
    {
        Folder = Folder.Text.Trim(), DependsOn = Depends.Text.Trim(), Restore = Restore.Text.Trim(),
        Build = BuildCheck.Text.Trim(), Test = Test.Text.Trim(), Run = RunApp.Text.Trim(),
        Package = Package.Text.Trim(), Symbols = Symbols.Text.Trim()
    };

    private void Add(object sender, RoutedEventArgs e)
    {
        if (_items.Count >= LanguagePlan.Limit) { Notice.Text = "Component limit reached."; return; }
        Save();
        _items.Add(new LanguageProfile { Folder = "" });
        Refresh(_items.Count - 1);
    }

    private void Remove(object sender, RoutedEventArgs e)
    {
        if (_items.Count == 1) return;
        _items.RemoveAt(_index);
        Refresh(Math.Min(_index, _items.Count - 1));
    }

    private void MoveUp(object sender, RoutedEventArgs e)
    {
        if (_index == 0) return;
        Save();
        (_items[_index], _items[_index - 1]) = (_items[_index - 1], _items[_index]);
        Refresh(_index - 1);
    }

    private LanguagePlan Draft()
    {
        Save();
        var result = new LanguagePlan
        {
            Main = _items[0], Additional = [.. _items.Skip(1)], RestoreFirst = RestoreFirst.IsChecked == true,
            AffectedOnly = Affected.IsChecked == true
        };
        result.Validate();
        return result;
    }

    private async void Import(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = Filter };
        if (!Dialogs.Pick(this, picker)) return;
        var path = picker.FileName;
        IsEnabled = false;
        try
        {
            var plan = await Task.Run(() =>
            {
                using var stream = File.OpenRead(path);
                if (stream.Length > ProfileTemplate.MaxBytes) throw new IOException("Template exceeds 1 MiB.");
                var bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
                return ProfileTemplate.Parse(bytes);
            });
            if (!IsLoaded) return;
            var commands = string.Join("\n\n", plan.Components().Select(c =>
                $"{c.Language} · {c.Folder}\n{c.Restore}\n{c.Build}\n{c.Test}\n{c.Run}\n{c.Package}\n{c.Symbols}"));
            if (Dialogs.Confirm(this, "Replace this draft with local commands from a trusted file?\n" +
                "Review every component before saving. Existing project checks will use these commands.\n\n" +
                TextPreview.Prefix(commands, PreviewLimit), "Import profiles", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _items.Clear();
            _items.AddRange(plan.Components());
            RestoreFirst.IsChecked = plan.RestoreFirst;
            Affected.IsChecked = plan.AffectedOnly;
            Refresh(0);
            Notice.Text = "Review all imported commands before applying this draft.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
        finally { IsEnabled = true; }
    }

    private async void Export(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.SaveFileDialog { Filter = Filter, FileName = "selkie-profile.json" };
        if (!Dialogs.Pick(this, picker)) return;
        IsEnabled = false;
        try
        {
            var path = picker.FileName;
            var draft = Draft();
            await Task.Run(() => File.WriteAllBytes(path, ProfileTemplate.Export(draft)));
            Notice.Text = "Profile exported. Check command text for sensitive values before sharing.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
        finally { IsEnabled = true; }
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        try { Result = Draft(); DialogResult = true; }
        catch (ArgumentException ex) { Notice.Text = ex.Message; }
    }

    internal LanguagePlan Result { get; private set; }
    private const int PreviewLimit = 800;
    private const string Filter = "Selkie language profile|*.json";
    private const int DetectionLimit = 100;
    private readonly string _root;
    private readonly List<LanguageProfile> _items;
    private List<LanguageProfile> _found = [];
    private bool _binding;
    private int _index;
}
