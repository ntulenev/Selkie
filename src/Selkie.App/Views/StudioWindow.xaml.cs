using Selkie.App.Hosting;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Selkie.Models.Board;
using Selkie.Models.Projects;
using Selkie.Persistence;
using Selkie.Presentation;
using Selkie.Presentation.ViewModels;

namespace Selkie.App.Views;

/// <summary>
/// Coordinates the selected checkout, run profiles and review drafts.
/// </summary>
public partial class StudioWindow : Window
{
    internal DesktopDialogs Dialogs { get; init; } = new();

    internal StudioWindow(Window owner, BoardViewModel board, IRunSession services)
    {
        Owner = owner;
        _board = board;
        _services = services;
        _project = board.Project!;
        _environment = new ServicesViewModel(services, _project, text => Notice.Text = text);
        _task = board.Selected;
        _saved = board.Workspace.Launches.GetValueOrDefault(_project.Id) ?? [];
        InitializeComponent();
        WindowBounds.Fit(this);
        MinWidth = Math.Min(Width, MIN_WIDTH);
        MinHeight = Math.Min(Height, MIN_HEIGHT);
        Viewport.ItemsSource = new[] { new { Label = "Desktop" }, new { Label = "Tablet" }, new { Label = "Mobile" } };
        Viewport.SelectedIndex = 0;
        Checkout.Items.Add(new { Label = "Project checkout" });
        if (_task?.Isolated == true) Checkout.Items.Add(new { Label = "Task · " + _task.Title });
        Checkout.SelectedIndex = 0;
        FocusMode.IsChecked = board.Workspace.FocusStudio;
        ApplyMode();
        Loaded += (_, _) => LaunchTab.Focus();
        SizeChanged += (_, _) => FitPanels();
        Coding.IsVisibleChanged += (_, _) => FitPanels();
        ListKits();
        LoadRequests();
        Scenario.Text = _board.Workspace.Scenarios.GetValueOrDefault(_project.Id, "exists body");
        Closed += (_, _) => _check?.Cancel();
        Closed += (_, _) => _package?.Cancel();
        _timer.Tick += (_, _) => RefreshRun();
        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) =>
        {
            _closed = true;
            _lifetime.Cancel();
            _lifetime.Dispose();
            _timer.Stop();
            _web?.Dispose();
        };
    }

    private IEnumerable<LaunchProfile> LanguageRuns()
    {
        foreach (var component in _project.Policy.Languages.Components())
        {
            if (string.IsNullOrWhiteSpace(component.Run)) continue;
            yield return new LaunchProfile
            {
                Name = $"{component.Language} · {component.Folder}", Command = component.Run, Folder = component.Folder
            };
        }
        foreach (var component in _project.Policy.Languages.Components())
        {
            if (string.IsNullOrWhiteSpace(component.Package)) continue;
            yield return new LaunchProfile
            {
                Name = $"Package {component.Language} · {component.Folder}",
                Command = component.Package, Folder = component.Folder
            };
        }
    }

    private async void SwitchRoot(object sender, SelectionChangedEventArgs e)
    {
        var root = Checkout.SelectedIndex == 1 ? GitWorkspace.Location(_project, _task!) : _project.Path.Value;
        _root = root;
        _before = null;
        ShowSuite();
        Bearer.Clear();
        RootLabel.Text = _project.Name;
        RootLabel.ToolTip = root;
        _web?.Dispose();
        _web = null;
        Surface.Children.Clear();
        Message.Clear();
        ResetImage();
        Address.Clear();
        Output.Clear();
        _detected = [];
        Populate();
        ChangedRoot();
        try
        {
            var profiles = await Task.Run(() => LanguageRuns().Concat(CheckoutFiles.Detect(root))
                .Take(MAX_PROFILES).ToList());
            if (_closed || _root != root) return;
            if (_variant is { } variant && Checkout.SelectedIndex == 1) profiles.Insert(0, variant);
            _detected = profiles;
            if (Current() == Profiles.SelectedItem as LaunchProfile && !_combined)
                Populate(Checkout.SelectedIndex == 1 ? _variant?.Name : null);
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    partial void ChangedRoot();

    private void Populate(string? name = null)
    {
        var choices = _services.Profiles(_root).Concat(_saved).Concat(_detected)
            .Append(new LaunchProfile()).DistinctBy(p => p.Name).ToList();
        Profiles.ItemsSource = choices;
        Profiles.SelectedItem = choices.FirstOrDefault(p => p.Name == name) ?? choices[0];
    }

    private LaunchProfile Current() => new()
    {
        Name = Label.Text.Trim(), Folder = Folder.Text, Command = Command.Text, Variables = Variables.Text,
        Grouped = Grouped.IsChecked == true, After = Depends.Text.Trim(), SecretName = SecretKey.Text.Trim(),
        Url = Endpoint.Text.Trim(), Preview = PreviewOnRun.IsChecked == true, StopCommand = StopCommand.Text
    };

    private void PickProfile(object sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is not LaunchProfile profile) return;
        Label.Text = profile.Name;
        Folder.Text = profile.Folder;
        Command.Text = profile.Command;
        Variables.Text = profile.Variables;
        Grouped.IsChecked = profile.Grouped;
        Depends.Text = profile.After;
        SecretKey.Text = profile.SecretName;
        SecretValue.Clear();
        Endpoint.Text = profile.Url;
        StopCommand.Text = profile.StopCommand;
        PreviewOnRun.IsChecked = profile.Preview;
        Output.Clear();
        RefreshRun();
    }

    private async void SaveProfile(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = Current();
            _services.Validate(_root, profile);
            _services.Arm(_root, profile, false);
            LaunchProfile.CheckName(_saved, profile.Name);
            await SaveProfilesAsync([profile, .. _saved.Where(p => p.Name != profile.Name)]);
            if (_closed) return;
            Populate(profile.Name);
            Notice.Text = "Profile saved locally. Environment values are stored in plain text.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async Task SaveProfilesAsync(List<LaunchProfile> next)
    {
        var launches = _board.Workspace.Launches;
        var previous = launches.GetValueOrDefault(_project.Id);
        Pages.IsEnabled = Checkout.IsEnabled = false;
        try
        {
            launches[_project.Id] = next;
            await _board.SaveLayoutAsync();
            _saved = next;
        }
        catch
        {
            if (ReferenceEquals(launches.GetValueOrDefault(_project.Id), next))
            {
                if (previous == null) launches.Remove(_project.Id);
                else launches[_project.Id] = previous;
            }
            throw;
        }
        finally { Pages.IsEnabled = Checkout.IsEnabled = true; }
    }

    private void Forget(object sender, RoutedEventArgs e)
    {
        _services.Arm(_root, Current(), false);
        _saved.RemoveAll(p => p.Name == Current().Name);
        _board.SaveLayout();
        Populate();
    }

    private bool Confirm(LaunchProfile profile, string title) =>
        Dialogs.Confirm(this, $"Run directly on Windows in {_root}\\{profile.Folder}?\n\n{profile.Command}\n" +
            $"Credential variable: {profile.SecretName}\nStop command: {profile.StopCommand}\n\nOnly approve trusted projects and settings.",
            title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void Arm(object sender, RoutedEventArgs e)
    {
        var profile = Current();
        try
        {
            if (Automatic.IsChecked == true)
            {
                _services.Validate(_root, profile);
                if (!Confirm(profile, "Allow automatic runs after each implementation in this checkout?"))
                    Automatic.IsChecked = false;
            }
            _services.Arm(_root, profile, Automatic.IsChecked == true);
        }
        catch (Exception ex) { Automatic.IsChecked = false; Notice.Text = ex.Message; }
    }

    private async void Run(object sender, RoutedEventArgs e)
    {
        var profile = Current();
        if (!Confirm(profile, "Launch configuration")) return;
        try
        {
            await _services.Change(_root, profile, true);
            Populate(profile.Name);
            RefreshRun();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async void Stop(object sender, RoutedEventArgs e)
    {
        var profile = Current();
        _services.Arm(_root, profile, false);
        try { await _services.Change(_root, profile, false); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    private async void RefreshRun()
    {
        RefreshGroup();
        RefreshCoding();
        ContinueTask.IsEnabled = _board.CanContinue && _task?.Id == _board.Selected?.Id;
        var profile = Current();
        Automatic.IsChecked = _services.Armed(_root, profile);
        var run = _services.Find(_root, profile.Name);
        var running = run?.Running == true;
        StartButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        RestartButton.Visibility = StopButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        var output = run?.Output ?? "";
        Diagnostics.Visibility = output.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (run == null)
        {
            State.Text = "Idle";
            if (Output.Text.Length > 0) Output.Clear();
            return;
        }
        State.Text = run.Running ? $"Running  ·  {DateTime.UtcNow - run.Started:hh\\:mm\\:ss}" : run.Status;
        LiveOutput.Update(Output, output);
        if (_combined || _check != null || !run.Running || run.Url.Length == 0 || _previewed == run) return;
        _previewed = run;
        Address.Text = run.Url;
        if (!run.Profile.Preview || _package != null) return;
        try
        {
            var ready = await _services.ReadyAsync(run, _lifetime.Token);
            if (_closed || _previewed != run || _services.Find(_root, Current().Name) != run) return;
            if (!ready)
            {
                Notice.Text = "Preview unavailable. Verify the URL and retry in Preview.";
                return;
            }
            Notice.Text = $"{profile.Name} is ready";
            await Navigate();
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception error) { Notice.Text = error.GetBaseException().Message; }
    }

    private async void RunChecked(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = Current();
            _ = BrowserChecks.Parse(Scenario.Text);
            _services.Validate(_root, profile);
            if (profile.Url.Length == 0) throw new ArgumentException("Enter the expected loopback URL first.");
            var prompt = $"Restart {profile.Name} in {_root}\\{profile.Folder} on Windows?\n{profile.Command}\n" +
                $"Stop command: {profile.StopCommand}\n\nRun against {profile.Url}:\n{Scenario.Text}";
            if (Dialogs.Confirm(this, prompt, "Run and check", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes) await LaunchAndCheck(profile);
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    internal Task LaunchAndCheck(LaunchProfile profile) =>
        WithCheckProgress(async token =>
        {
            Notice.Text = "Starting local service…";
            await _services.Change(_root, profile, true);
            var run = _services.Find(_root, profile.Name)!;
            _previewed = run;
            token.ThrowIfCancellationRequested();
            Notice.Text = "Waiting for the local service…";
            if (!await _services.ReadyAsync(run, token))
            {
                token.ThrowIfCancellationRequested();
                if (!run.Running) throw new InvalidOperationException($"Service stopped · {run.Status}");
                throw new TimeoutException("Service did not become ready. See the run output.");
            }
            token.ThrowIfCancellationRequested();
            Address.Text = profile.Url;
            Notice.Text = "Opening local preview…";
            await Navigate(true, token);
            token.ThrowIfCancellationRequested();
            if (!run.Running) throw new InvalidOperationException($"Service stopped · {run.Status}");
            await EvaluatePage(null, token);
        });

    private void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void Experiments(object sender, RoutedEventArgs e)
    {
        var dialog = new ExperimentWindow(this, _board);
        if (dialog.ShowDialog() != true || dialog.Selected is not { } item) return;
        _board.OpenSession(item.Id);
        Checkout.SelectedIndex = 0;
        if (Checkout.Items.Count > 1) Checkout.Items.RemoveAt(1);
        _task = item;
        Checkout.Items.Add(new { Label = item.Title });
        Checkout.SelectedIndex = 1;
        var main = _project.Policy.Languages.Main;
        var url = $"http://127.0.0.1:{ServiceGroup.Available(0)}";
        var config = new LaunchProfile
        {
            Name = item.Title, Folder = main.Folder, Command = main.Run, Url = url,
            Variables = EnvironmentPlan.Variable(main.Language, url)
        };
        _variant = config;
        _detected.Insert(0, config);
        Populate(config.Name);
        Pages.SelectedIndex = 0;
        Notice.Text = "Check the port variable and command before launching this variant.";
    }

    private void Terminals(object sender, RoutedEventArgs e) => new ShellWindow(this, _root).Show();

    private void WorkspaceTools(object sender, RoutedEventArgs e)
    {
        var control = (Button)sender;
        control.ContextMenu.PlacementTarget = control;
        control.ContextMenu.IsOpen = true;
    }

    private void OpenDatabase(object sender, RoutedEventArgs e) => new DatabaseWindow(this).ShowDialog();

    private void Exit(object sender, RoutedEventArgs e) => Close();

    private void Maximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;

    private void DismissOnEscape(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled && !e.IsRepeat)
            e.Handled = HandleStudioKey(e.Key, Keyboard.Modifiers);
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.IsRepeat || e.Key == Key.Escape || Checkout.IsDropDownOpen) return;
        e.Handled = HandleStudioKey(e.Key, Keyboard.Modifiers);
    }

    internal bool HandleStudioKey(Key key, ModifierKeys modifiers)
    {
        if (key == Key.Escape && !Header.IsVisible) Full(this, new RoutedEventArgs());
        else if (key == Key.Escape && Coding.IsVisible) ToggleCoding(this, new RoutedEventArgs());
        else if (key == Key.Escape) Close();
        else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.F5)
            StartPrototype(this, new RoutedEventArgs());
        else if (modifiers == ModifierKeys.Control && key == Key.J) ToggleCoding(this, new RoutedEventArgs());
        else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.F)
        {
            FocusMode.IsChecked = !FocusMode.IsChecked;
            ToggleFocus(this, new RoutedEventArgs());
        }
        else if (modifiers == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9 && Pages.IsEnabled)
        {
            var tabs = VisiblePages();
            var index = key - Key.D1;
            if (index >= tabs.Length) return false;
            Pages.SelectedItem = tabs[index];
            if (!Pages.IsVisible) Coding.Visibility = Visibility.Collapsed;
        }
        else return false;
        return true;
    }

    private TabItem[] VisiblePages() =>
        Pages.Items.OfType<TabItem>().Where(tab => tab.Visibility == Visibility.Visible).ToArray();

    private void ToggleFocus(object sender, RoutedEventArgs e)
    {
        ApplyMode();
        _board.Workspace.FocusStudio = FocusMode.IsChecked;
        _board.SaveLayout();
    }

    private void ApplyMode()
    {
        foreach (var tab in Pages.Items.OfType<TabItem>())
        {
            var essential = tab == LaunchTab || tab == BrowserTab || tab == FeedbackTab || tab == ExplorerTab;
            tab.Visibility = essential || !FocusMode.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        }
        var tabs = VisiblePages();
        if (Pages.SelectedItem is not TabItem { Visibility: Visibility.Visible }) LaunchTab.IsSelected = true;
        for (var index = 0; index < tabs.Length; index++) tabs[index].ToolTip = $"Ctrl+{index + 1}";
        StudioTitle.Text = FocusMode.IsChecked ? "Focus mode" : "Prototype workspace";
        Notice.Text = FocusMode.IsChecked ? "Tools → Focus mode to restore all tabs. Ctrl+J opens coding chat." :
            "Ctrl+1–9 switches tabs. Ctrl+J opens coding chat. Only run trusted commands.";
    }

    private void FitPanels()
    {
        const double splitWidth = 1180;
        const double chatWidth = 388;
        var single = ActualWidth < splitWidth && Coding.IsVisible;
        StudioTitle.Visibility = ActualWidth < MIN_WIDTH ? Visibility.Collapsed : Visibility.Visible;
        Coding.Width = single ? Math.Max(0, ActualWidth - Frame.BorderThickness.Left - Frame.BorderThickness.Right) : chatWidth;
        Pages.Visibility = single ? Visibility.Collapsed : Visibility.Visible;
    }

    internal bool FollowUp { get; private set; }

    private const int MIN_WIDTH = 930;
    private const int MIN_HEIGHT = 590;
    private const int MAX_PROFILES = 60;
    private readonly CancellationTokenSource _lifetime = new();
    private static readonly TimeSpan _delay = TimeSpan.FromMilliseconds(500);
    private readonly DispatcherTimer _timer = new() { Interval = _delay };
    private readonly BoardViewModel _board;
    private readonly ServicesViewModel _environment;
    private readonly IRunSession _services;
    private readonly Project _project;
    private LaunchProfile? _variant;
    private WorkItem? _task;
    private List<LaunchProfile> _saved;
    private List<LaunchProfile> _detected = [];
    private string _root = "";
    private IRunHandle? _previewed;
    private bool _combined;
    private bool _closed;
}
