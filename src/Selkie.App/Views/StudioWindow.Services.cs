using System.Net.NetworkInformation;
using System.Windows;
using Selkie.Presentation;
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
            var language = _project.Policy.Languages.Components().FirstOrDefault(p =>
                p.Folder == Folder.Text)?.Language ?? _project.Policy.Languages.Main.Language;
            var variable = EnvironmentPlan.Variable(language, Endpoint.Text);
            if (variable.Length == 0) variable = "PORT=" + new Uri(Endpoint.Text).Port;
            Variables.Text = string.Join("\n", Variables.Text.Split('\n')
                .Where(line => !line.StartsWith(variable.Split('=')[0] + "=", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(line)).Append(variable));
            Notice.Text = "Review the port and disable conflicting launch settings before running.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private void DiagnoseGroup(object sender, RoutedEventArgs e)
    {
        var report = new List<string>();
        foreach (var p in _saved.Where(p => p.Grouped).Append(Current()).DistinctBy(p => p.Name))
        {
            var run = _services.Find(_root, p.Name);
            if (run == null) continue;
            var hint = RuntimeEvidence.Describe(run.Output);
            if (hint.Length == 0 && (run.Running || run.Status == "Exit 0")) continue;
            report.Add($"{p.Name} · {run.Status} · {hint}");
        }
        if (report.Count == 0) { Notice.Text = "No recognized service failures in the latest output."; return; }
        Prompt.Text = (Prompt.Text + "\nInvestigate and reproduce these local failures, add regression tests, " +
            "fix their causes and rerun checks.\n" + string.Join("\n", report)).Trim();
        Coding.Visibility = Visibility.Visible;
        Notice.Text = "Review the incident summary before sending. Raw output stays local.";
    }

    private void PrepareEnvironment(object sender, RoutedEventArgs e)
    {
        try
        {
            var profiles = EnvironmentPlan.Prepare(_project.Policy.Languages, HasCompose());
            foreach (var p in profiles) _services.Validate(_root, p);
            var fresh = profiles.Where(p => !_saved.Any(s =>
                s.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase))).ToList();
            if (fresh.Count == 0) throw new ArgumentException("No new launch profiles. Edit existing services under Run.");
            var list = string.Join("\n\n", fresh.Select(p => $"{p.Name} · {p.Command}\n{p.Variables}"));
            if (MessageBox.Show(this, list + "\n\nSave these profiles? Check port variables and remove any CLI-only " +
                "programs before starting. Existing profiles stay unchanged.", "Prepare environment",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _saved.AddRange(fresh);
            _board.Workspace.Launches[_project.Id] = _saved;
            _board.SaveLayout();
            Populate(fresh[0].Name);
            Notice.Text = "Profiles saved. Confirm each port setting and supply required credentials under Run.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
    }

    private List<LaunchProfile> RestoreCommands() =>
        _project.Policy.Languages.Components().Where(c => !string.IsNullOrWhiteSpace(c.Restore))
            .Select(c => new LaunchProfile { Name = $"Restore {c.Folder}", Command = c.Restore, Folder = c.Folder })
            .ToList();

    private async Task RestoreAsync(string root, List<LaunchProfile> commands)
    {
        foreach (var command in commands)
        {
            _lifetime.Token.ThrowIfCancellationRequested();
            Notice.Text = command.Name;
            var run = new LocalRun(root, command);
            run.Start();
            try { await run.Completion.WaitAsync(RestoreLimit, _lifetime.Token); }
            finally { await run.Stop(); }
            if (run.Status != "Exit 0")
            {
                _restoreResult = run.Output;
                throw new InvalidOperationException($"{command.Name} · {run.Status}");
            }
        }
        _restoreResult = "Dependencies restored.";
        Notice.Text = _restoreResult;
    }

    private async void RestoreEnvironment(object sender, RoutedEventArgs e)
    {
        var root = _root;
        var commands = RestoreCommands();
        if (commands.Count == 0) { Notice.Text = "Configure restore commands first."; return; }
        var details = string.Join("\n", commands.Select(c => $"{c.Folder} · {c.Command}"));
        if (MessageBox.Show(this, $"Download dependencies and run these commands on Windows in {root}?\n\n{details}",
            "Restore dependencies", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            != MessageBoxResult.Yes) return;
        Pages.IsEnabled = Checkout.IsEnabled = false;
        try
        {
            await RestoreAsync(root, commands);
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
        finally { Pages.IsEnabled = Checkout.IsEnabled = true; }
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
        var text = string.Join("\n\n", rows.Prepend(_restoreResult)).Trim();
        if (GroupLog.Text != text) GroupLog.Text = text;
    }

    private async void GroupAction(object sender, RoutedEventArgs e)
    {
        var root = _root;
        var token = _lifetime.Token;
        try
        {
            var stop = ((Button)sender).Tag as string == "stop";
            var restart = ((Button)sender).Tag as string == "restart";
            var retry = ((Button)sender).Tag as string == "retry";
            var ordered = ServiceGroup.Order(_saved);
            if (stop) ordered.Reverse();
            var operations = string.Join("\n", ordered.Select(p =>
                $"{p.Name} · {p.Folder} · {p.Command} · stop {p.StopCommand} · secret variable {p.SecretName}"));
            if (MessageBox.Show(this, $"{root}\n\n{operations}\n\nOnly run trusted commands.",
                stop ? "Stop environment?" : "Run services on Windows?", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Pages.IsEnabled = Checkout.IsEnabled = false;
            if (!stop) ValidatePorts(root, ordered);
            if (restart)
            {
                foreach (var profile in ordered.AsEnumerable().Reverse())
                    await _services.Change(root, profile, false);
            }
            foreach (var profile in ordered)
            {
                token.ThrowIfCancellationRequested();
                var key = (root, profile.Name);
                if (stop)
                {
                    _services.Arm(root, profile, false);
                    await _services.Change(root, profile, false);
                    _health.Remove(key);
                    continue;
                }
                await StartService(root, profile, retry, token);
            }
            Notice.Text = stop ? "Environment stopped." : "Environment startup complete.";
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
        finally { Pages.IsEnabled = Checkout.IsEnabled = true; }
    }

    private void ValidatePorts(string root, IEnumerable<LaunchProfile> ordered)
    {
        var ports = new HashSet<int>();
        foreach (var profile in ordered)
        {
            _services.Validate(root, profile);
            if (profile.Url.Length == 0) continue;
            var port = new Uri(profile.Url).Port;
            if (!ports.Add(port)) throw new ArgumentException($"Duplicate port {port}.");
            if (_services.Find(root, profile.Name)?.Running != true &&
                IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(ep => ep.Port == port))
                throw new ArgumentException($"Port {port} is already listening.");
        }
    }

    private async Task StartService(string root, LaunchProfile profile, bool retry, CancellationToken token)
    {
        var key = (root, profile.Name);
        var run = _services.Find(root, profile.Name);
        Notice.Text = $"Starting {profile.Name}…";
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

    private static readonly TimeSpan RestoreLimit = TimeSpan.FromMinutes(15);
    private string _restoreResult = "";
    private readonly Dictionary<(string Root, string Name), string> _health = [];
}
