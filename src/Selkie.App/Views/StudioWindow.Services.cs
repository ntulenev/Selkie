using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using Selkie.App.Hosting;

namespace Selkie.App.Views;

/// <summary>
/// Starts reviewed services in dependency order and displays local output.
/// </summary>
public partial class StudioWindow
{
    private void Credential(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = Current();
            var vault = new WindowsCredentials();
            var key = ServiceGroup.Key(_root, profile);
            if (((Button)sender).Tag != null) vault.Forget(key);
            else vault.Store(key, SecretValue.Password);
            Notice.Text = "Credential Manager updated. Save the profile to retain the variable name.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
        finally { SecretValue.Clear(); }
    }

    private void FreePort(object sender, RoutedEventArgs e)
    {
        try
        {
            Endpoint.Text = $"http://127.0.0.1:{ServiceGroup.Available(0)}";
            Variables.Text = string.Join("\n", Variables.Text.Split('\n')
                .Where(line => !line.StartsWith("ASPNETCORE_URLS=", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(line)).Append($"ASPNETCORE_URLS={Endpoint.Text}"));
            Notice.Text = "Review the port and disable conflicting launch settings before running.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void RefreshGroup()
    {
        if (!ServicesTab.IsSelected) return;
        const int tail = 3000;
        var rows = _saved.Where(p => p.Grouped).Select(p =>
        {
            var run = _services.Find(_root, p.Name);
            var output = run?.Output ?? "";
            return $"{p.Name}   ·   {run?.Status ?? "Idle"}   {run?.Url ?? p.Url}   " +
                $"{_health.GetValueOrDefault((_root, p.Name))}\n{output[Math.Max(0, output.Length - tail)..]}";
        });
        var text = string.Join("\n\n", rows);
        if (GroupLog.Text != text) GroupLog.Text = text;
    }

    private async void GroupAction(object sender, RoutedEventArgs e)
    {
        var root = _root;
        var token = _lifetime.Token;
        try
        {
            var stop = ((Button)sender).Tag as string == "stop";
            var retry = ((Button)sender).Tag as string == "retry";
            var ordered = ServiceGroup.Order(_saved);
            if (stop) ordered.Reverse();
            var operations = string.Join("\n", ordered.Select(p =>
                $"{p.Name} · {p.Folder} · {p.Command} · stop {p.StopCommand} · secret variable {p.SecretName}"));
            if (MessageBox.Show(this, $"{root}\n\n{operations}\n\nOnly run trusted commands.",
                stop ? "Stop environment?" : "Run services on Windows?", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Pages.IsEnabled = Checkout.IsEnabled = false;
            var ports = new HashSet<int>();
            foreach (var profile in ordered.Where(_ => !stop))
            {
                _services.Validate(root, profile);
                if (profile.Url.Length == 0) continue;
                var port = new Uri(profile.Url).Port;
                if (!ports.Add(port)) throw new ArgumentException($"Duplicate port {port}.");
                if (_services.Find(root, profile.Name)?.Running != true &&
                    IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(ep => ep.Port == port))
                    throw new ArgumentException($"Port {port} is already listening.");
            }
            foreach (var profile in ordered)
            {
                token.ThrowIfCancellationRequested();
                var key = (root, profile.Name);
                var run = _services.Find(root, profile.Name);
                if (stop)
                {
                    _services.Arm(root, profile, false);
                    await _services.Change(root, profile, false);
                    _health.Remove(key);
                    continue;
                }
                if (run?.Running == true && run.Profile != profile)
                    throw new InvalidOperationException($"Stop the previous {profile.Name} configuration first.");
                if (run?.Running != true || retry && _health.GetValueOrDefault(key) == "Failed")
                {
                    await _services.Change(root, profile, true);
                    run = _services.Find(root, profile.Name) ?? throw new InvalidOperationException(profile.Name);
                }
                _health[key] = "Starting";
                if (profile.Url.Length != 0 && !await _services.ReadyAsync(run, token) || !run.Running)
                {
                    _health[key] = "Failed";
                    throw new InvalidOperationException($"{profile.Name} failed to start. Inspect the log.");
                }
                _health[key] = profile.Url.Length > 0 ? "TCP ready at startup" : "Started without a probe";
            }
            Notice.Text = stop ? "Environment stopped." : "Environment startup complete.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
        finally { Pages.IsEnabled = Checkout.IsEnabled = true; }
    }

    private readonly Dictionary<(string Root, string Name), string> _health = [];
}
