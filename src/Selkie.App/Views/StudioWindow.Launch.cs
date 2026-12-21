using System.Windows;
using Selkie.App.Hosting;
using Selkie.Presentation;

namespace Selkie.App.Views;

/// <summary>
/// Reviews a single startup request and unwinds only services started by that request on failure.
/// </summary>
public partial class StudioWindow
{
    private async void StartPrototype(object sender, RoutedEventArgs e)
    {
        if (!Pages.IsEnabled || _combined || _check != null || _package != null) return;
        try
        {
            var generate = !_saved.Any(p => p.Grouped);
            var profiles = !generate ? ServiceGroup.Order(_saved) :
                ServiceGroup.Order(EnvironmentPlan.Prepare(_project.Policy.Languages, HasCompose()));
            if (generate && profiles.Any(p => _saved.Any(s =>
                s.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Enable Include in environment for your saved profiles first.");
            var restore = _environment.RestoreCommands();
            var steps = restore.Concat(profiles).Select(p => $"{p.Name} · {p.Folder}\n{p.Command}" +
                (p.Url.Length == 0 ? "" : $"\n{p.Url}") +
                (p.StopCommand.Length == 0 ? "" : $"\nStop: {p.StopCommand}") +
                (p.SecretName.Length == 0 ? "" : $"\nCredential: {p.SecretName}"));
            var prompt = (generate ? "Save the suggested profiles for this project?\n" : "") +
                $"Restore dependencies, start services and open a preview in {_root}?\n\n" +
                string.Join("\n\n", steps) + "\n\nReview these local commands. Existing services keep running.";
            if (MessageBox.Show(this, prompt, "Launch prototype", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (generate)
            {
                foreach (var profile in profiles) _services.Validate(_root, profile);
                _saved.AddRange(profiles);
                _board.Workspace.Launches[_project.Id] = _saved;
                Pages.IsEnabled = Checkout.IsEnabled = false;
                try { await _board.SaveLayoutAsync(); }
                finally { Pages.IsEnabled = Checkout.IsEnabled = true; }
                if (_closed) return;
            }
            await LaunchPrototype(profiles, restore);
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private bool HasCompose() => new[] { "compose.yaml", "compose.yml", "docker-compose.yml", "docker-compose.yaml" }
        .Any(name => System.IO.File.Exists(System.IO.Path.Combine(_root, name)));

    internal async Task LaunchPrototype(List<LaunchProfile> profiles, List<LaunchProfile> restore)
    {
        var root = _root;
        var token = _lifetime.Token;
        _combined = true;
        Pages.IsEnabled = Checkout.IsEnabled = false;
        try
        {
            await _environment.LaunchAsync(root, profiles, restore, async preview =>
            {
                Populate((preview ?? profiles.Last()).Name);
                if (preview == null) { Notice.Text = "Services started without a preview URL."; return; }
                _previewed = _services.Find(root, preview.Name);
                Address.Text = preview.Url;
                if (!Pages.IsVisible) Coding.Visibility = Visibility.Collapsed;
                await Navigate(true);
                Notice.Text = "Prototype ready. Use Checks to test the page.";
            }, token);
        }
        finally
        {
            _combined = false;
            Pages.IsEnabled = Checkout.IsEnabled = true;
        }
    }
}
