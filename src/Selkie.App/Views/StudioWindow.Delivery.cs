using System.IO;
using System.Diagnostics;
using System.Windows;
using Selkie.Models.Board;
using Selkie.App.Hosting;
using Selkie.Presentation;

namespace Selkie.App.Views;

/// <summary>
/// Reviews build artifacts and local documentation before writing a versioned package.
/// </summary>
public partial class StudioWindow
{
    private void PublishProfile(object sender, RoutedEventArgs e)
    {
        try
        {
            var main = _project.Policy.Languages.Main;
            if (main.Language != ".NET" || main.Package != new Selkie.Models.Projects.LanguageProfile().Package)
            {
                if (string.IsNullOrWhiteSpace(main.Package)) throw new ArgumentException("Configure a package command first.");
                var package = LanguageRuns().First(p => p.Folder == main.Folder && p.Name.StartsWith("Package "));
                _detected.Insert(0, package);
                Populate(package.Name);
                Pages.SelectedIndex = 0;
                Notice.Text = "Review the package command before Run. Select its output under Delivery.";
                return;
            }
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = ".NET project|*.csproj", InitialDirectory = _root };
            if (picker.ShowDialog(this) != true) return;
            var path = Path.GetRelativePath(_root, picker.FileName);
            CheckoutFiles.Resolve(_root, path);
            if (!Version.TryParse(ReleaseVersion.Text.Trim(), out var version) || version.Build < 0 ||
                version.Revision >= 0) throw new ArgumentException("Choose a stable X.Y.Z version.");
            var folder = $"artifacts/publish/{Path.GetFileNameWithoutExtension(path)}/{version}";
            var profile = new LaunchProfile
            {
                Name = $"Publish {path} · {version}", Folder = ".",
                Command = $"dotnet publish './{path.Replace("'", "''")}' -c Release -p:Version={version} " +
                    $"-o './{folder.Replace("'", "''")}'"
            };
            _detected.Insert(0, profile);
            Populate(profile.Name);
            Distribution.Text = folder;
            Pages.SelectedIndex = 0;
            Notice.Text = "Review the publish command before Run. Return to Delivery to scan the output.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async void ScanDistribution(object sender, RoutedEventArgs e)
    {
        var root = _root;
        var source = Distribution.Text;
        try
        {
            _manifest = [];
            Manifest.Clear();
            var files = await Task.Run(() => LocalDelivery.Manifest(root, source));
            if (root != _root || source != Distribution.Text || _closed) return;
            _manifest = files;
            _reviewedSource = source;
            Manifest.Text = string.Join(Environment.NewLine, files.Select(file => file.Name));
            Notice.Text = "Check the selected files for secrets before packaging.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void GenerateNotes(object sender, RoutedEventArgs e)
    {
        if (Notes.Text.Length > 0 && MessageBox.Show(this, "Replace the current notes?", "Generate README",
            MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var accepted = _board.Roadmap.Where(t => t.Stage == Stage.Done && t.SummaryOverride != "")
            .OrderByDescending(t => t.CompletedAt).Take(RECENT).Select(t => "- " + t.Title);
        Notes.Text = $"{_project.Name}\n\n## Requirements\n\n{_project.Policy.Standards.Stack}\n\n" +
            $"## Run\n\nExtract the ZIP and follow these steps:\n\n1. \n\n## Recent work\n\n" +
            string.Join("\n", accepted);
        Notice.Text = "Review recent titles and complete the run instructions before packaging.";
    }

    private async void Package(object sender, RoutedEventArgs e)
    {
        if (_manifest.Length == 0 || _reviewedSource != Distribution.Text)
        {
            Notice.Text = "Scan and review the current folder first.";
            return;
        }
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a release destination" };
        if (picker.ShowDialog(this) != true) return;
        var root = _root;
        var source = _reviewedSource;
        var version = ReleaseVersion.Text.Trim();
        var notes = Notes.Text;
        var reviewed = _manifest;
        var destination = picker.FolderName;
        if (MessageBox.Show(this, $"Package {reviewed.Length} files and README in {destination}\\v{version}?",
            "Create release", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        using var lifetime = new CancellationTokenSource();
        _package = lifetime;
        PackButton.IsEnabled = Checkout.IsEnabled = false;
        try
        {
            Notice.Text = "Packaging files…";
            _releasePath = await Task.Run(() => LocalDelivery.Package(root, source, destination, version,
                notes, reviewed, lifetime.Token));
            Notice.Text = $"Created ZIP, README and SHA256SUMS in {_releasePath}";
        }
        catch (OperationCanceledException) { Notice.Text = "Packaging cancelled."; }
        catch (Exception ex) { Notice.Text = ex.Message; }
        finally
        {
            _package = null;
            PackButton.IsEnabled = Checkout.IsEnabled = true;
        }
    }

    private void CancelPackage(object sender, RoutedEventArgs e) => _package?.Cancel();

    private void Reveal(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(_releasePath)) { Notice.Text = "Create a release first."; return; }
        try { Process.Start(new ProcessStartInfo(_releasePath) { UseShellExecute = true }); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private const int RECENT = 12;
    private (string Name, string Digest)[] _manifest = [];
    private string _reviewedSource = "";
    private string _releasePath = "";
    private CancellationTokenSource? _package;
}
